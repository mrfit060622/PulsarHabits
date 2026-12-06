"""Bridge HTTP local para o Claude via Claude Agent SDK (login do Claude Code).

Endpoints (contrato completo em README.md):
- GET  /health            processo vivo (rápido)
- GET  /health/profundo   chamada mínima ao Claude, no máximo 1x por hora (resultado em cache)
- POST /chat              contrato v1 (mantido para o PsyCortex): {"prompt"} -> {"response"}
- POST /v2/executar       contrato do PulsarHabits

Escuta só em 127.0.0.1. Uma chamada ao Claude por vez (semáforo com fila limitada).
O /v2 exige o cabeçalho X-Bridge-Token (BRIDGE_TOKEN do config.json do PulsarHabits).

`python claude_bridge.py` sobe um supervisor que roda o servidor como processo filho e o reinicia se cair
(o Agendador de Tarefas não reinicia um processo que morre depois de iniciado).
`python claude_bridge.py --servidor` roda só o servidor.
"""
from __future__ import annotations

import asyncio
import hmac
import json
import logging
import os
import re
import shutil
import subprocess
import sys
import threading
import time
import uuid
from datetime import datetime, timezone
from logging.handlers import RotatingFileHandler
from pathlib import Path
from typing import Any

import jsonschema
import uvicorn
from claude_agent_sdk import ClaudeAgentOptions, HookMatcher, query
from starlette.applications import Starlette
from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route

HOST = "127.0.0.1"
PORT = int(os.environ.get("PH_BRIDGE_PORT", "8765"))
RAIZ = Path(__file__).resolve().parent
AGENTES_DIR = Path(os.environ.get("PH_AGENTES_DIR", RAIZ.parent / "agentes")).resolve()
TMP_DIR = AGENTES_DIR / "_tmp"
CONFIG_SISTEMA = Path(os.environ.get("LOCALAPPDATA", "")) / "PulsarHabits" / "config.json"
# Perfil pessoal do usuário (nome, idade, metas): fora do repositório (ADR 0005). Modelo em agentes/perfil.exemplo.md.
PERFIL = Path(os.environ.get("PH_PERFIL", CONFIG_SISTEMA.parent / "perfil.md"))

TIMEOUT_PADRAO = 180
TIMEOUT_MAXIMO = 600
FILA_TIMEOUT_S = 300          # quanto uma chamada espera na fila antes de desistir
HEALTH_PROFUNDO_CACHE_S = 3600
NOME_AGENTE = re.compile(r"^[a-z0-9_-]{1,40}$")
FERRAMENTAS_PERMITIDAS = {"Read"}

LOG_DIR = RAIZ / "logs"
LOG_DIR.mkdir(exist_ok=True)
# supervisor e servidor em arquivos separados: no Windows dois processos não podem rotacionar o mesmo arquivo
EH_SUPERVISOR = __name__ == "__main__" and "--servidor" not in sys.argv
ARQUIVO_LOG = LOG_DIR / ("supervisor.log" if EH_SUPERVISOR else "bridge.log")
logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s %(levelname)s %(message)s",
    handlers=[
        logging.StreamHandler(),
        RotatingFileHandler(ARQUIVO_LOG, maxBytes=2_000_000, backupCount=5, encoding="utf-8"),
    ],
)
log = logging.getLogger("claude_bridge")


def ler_token() -> str:
    """PH_BRIDGE_TOKEN do ambiente ou BRIDGE_TOKEN do config.json do PulsarHabits. Nunca vai para o log."""
    if os.environ.get("PH_BRIDGE_TOKEN"):
        return os.environ["PH_BRIDGE_TOKEN"]
    try:
        return json.loads(CONFIG_SISTEMA.read_text(encoding="utf-8-sig")).get("BRIDGE_TOKEN", "") or ""
    except (OSError, ValueError):
        return ""


TOKEN = ler_token()
_semaforo = asyncio.Semaphore(1)
_health_cache: dict[str, Any] = {}


def erro(tipo: str, mensagem: str) -> dict:
    return {"ok": False, "erro": {"tipo": tipo, "mensagem": mensagem[:500]}}


# --------------------------------------------------------------------------- fila
class FilaCheia(Exception):
    pass


class _Vez:
    """Espera a vez no semáforo por no máximo `espera` segundos."""

    def __init__(self, espera: float):
        self.espera = espera

    async def __aenter__(self):
        try:
            await asyncio.wait_for(_semaforo.acquire(), timeout=self.espera)
        except asyncio.TimeoutError as exc:
            raise FilaCheia(f"Fila ocupada por mais de {self.espera:.0f}s.") from exc

    async def __aexit__(self, *exc):
        _semaforo.release()


# --------------------------------------------------------------------------- v1 (legado)
async def ask_claude(prompt: str) -> str:
    log.info("v1: requisição (%d caracteres)", len(prompt))
    options = ClaudeAgentOptions(max_turns=1, tools=[])
    parts = []
    async for message in query(prompt=prompt, options=options):
        for block in getattr(message, "content", None) or []:
            if hasattr(block, "text"):
                parts.append(block.text)
    return "\n".join(parts)


async def chat(request: Request):
    data = await request.json()
    prompt = data.get("prompt")
    if not prompt:
        return JSONResponse({"error": "Campo 'prompt' é obrigatório."}, status_code=400)
    try:
        async with _Vez(FILA_TIMEOUT_S):
            return JSONResponse({"response": await ask_claude(prompt)})
    except Exception as exc:  # noqa: BLE001
        log.exception("Erro no Claude Agent SDK (v1)")
        return JSONResponse({"error": type(exc).__name__, "message": str(exc)}, status_code=500)


# --------------------------------------------------------------------------- regras puras
def carregar_perfil() -> str:
    """Perfil local do usuário (ADR 0005); vazio se não houver."""
    try:
        return PERFIL.read_text(encoding="utf-8-sig").strip()
    except OSError:
        return ""


def carregar_prompt_sistema(agente: str) -> str:
    """CLAUDE.md comum + perfil local do usuário + corpo do arquivo do agente (sem o frontmatter). Lido a cada chamada."""
    comum = (AGENTES_DIR / "CLAUDE.md").read_text(encoding="utf-8")
    perfil = carregar_perfil()
    if perfil:
        comum = comum.strip() + "\n\n## Perfil do usuário\n" + perfil
    arquivo = AGENTES_DIR / "agents" / f"{agente}.md"
    if not arquivo.exists():
        raise FileNotFoundError(f"Agente '{agente}' não encontrado em {arquivo}")
    corpo = arquivo.read_text(encoding="utf-8")
    if corpo.startswith("---"):
        partes = corpo.split("---", 2)
        corpo = partes[2] if len(partes) == 3 else corpo
    return comum.strip() + "\n\n" + corpo.strip()


def modelo_do_agente(agente: str) -> str | None:
    """Valor de `model:` no cabeçalho do arquivo do agente (ex.: haiku). Sem ele, o padrão do Claude Code (ADR 0004)."""
    arquivo = AGENTES_DIR / "agents" / f"{agente}.md"
    if not arquivo.exists():
        return None
    texto = arquivo.read_text(encoding="utf-8")
    if not texto.startswith("---"):
        return None
    cabecalho = texto.split("---", 2)[1] if texto.count("---") >= 2 else ""
    for linha in cabecalho.splitlines():
        chave, _, valor = linha.partition(":")
        if chave.strip() == "model" and valor.strip():
            return valor.strip()
    return None


_PADROES_ERRO = [
    ("limite", re.compile(r"rate.?limit|usage limit|limit reached|quota|overloaded|\b429\b|\b529\b", re.I)),
    ("login", re.compile(r"not logged in|please run /login|/login|invalid api key|authentication|unauthori[sz]ed|oauth|"
                         r"credential|token (?:has )?expired|\b401\b|\b403\b", re.I)),
    ("timeout", re.compile(r"timed? ?out|timeout|deadline exceeded", re.I)),
    ("rede", re.compile(r"connection|network|getaddrinfo|econnrefused|econnreset|enotfound|eai_again|"
                        r"name resolution|unreachable|socket|ssl|offline", re.I)),
]


def classificar_erro(texto: str) -> str:
    """limite | login | timeout | rede | interno. A ordem importa: limite e login vencem timeout e rede."""
    for tipo, padrao in _PADROES_ERRO:
        if padrao.search(texto or ""):
            return tipo
    return "interno"


def extrair_json(texto: str) -> Any:
    """O objeto JSON da resposta: aceita o JSON puro, dentro de bloco ``` ou com texto em volta. ValueError se não houver."""
    t = (texto or "").strip()
    cerca = re.search(r"```(?:json)?\s*(.*?)```", t, re.S)
    if cerca:
        t = cerca.group(1).strip()
    try:
        return json.loads(t)
    except ValueError:
        pass
    inicio = t.find("{")
    fim = t.rfind("}")
    if inicio < 0 or fim <= inicio:
        raise ValueError("A resposta não contém um objeto JSON.")
    return json.loads(t[inicio:fim + 1])


def validar(texto: str, esquema: dict) -> tuple[Any, str | None]:
    """(objeto, None) se o texto tem JSON válido para o esquema; (None, motivo) se não."""
    try:
        obj = extrair_json(texto)
    except ValueError as exc:
        return None, f"JSON inválido: {exc}"
    erros = sorted(jsonschema.Draft202012Validator(esquema).iter_errors(obj), key=lambda e: list(e.path))
    if erros:
        motivos = [f"{'/'.join(map(str, e.path)) or '(raiz)'}: {e.message}" for e in erros[:5]]
        return None, "; ".join(motivos)
    return obj, None


def caminho_permitido(caminho: str, pasta: Path = TMP_DIR) -> bool:
    """O Read só pode abrir arquivos da pasta temporária de mídia (agentes/_tmp)."""
    if not caminho:
        return False
    p = Path(caminho)
    if not p.is_absolute():
        p = AGENTES_DIR / p
    try:
        p.resolve().relative_to(pasta.resolve())
        return True
    except ValueError:
        return False


async def restringir_read(entrada: dict, tool_use_id: str | None, contexto: Any) -> dict:
    """Hook PreToolUse: nega Read fora de agentes/_tmp."""
    caminho = (entrada.get("tool_input") or {}).get("file_path", "")
    if caminho_permitido(caminho):
        return {}
    log.warning("Read negado fora da pasta de mídia: %s", caminho)
    return {"hookSpecificOutput": {
        "hookEventName": "PreToolUse",
        "permissionDecision": "deny",
        "permissionDecisionReason": "Só é permitido ler as imagens indicadas no pedido.",
    }}


def copiar_arquivos(arquivos: list[str]) -> list[Path]:
    """Copia imagens para a pasta temporária dentro do cwd (o Read do Claude lê sem pedir permissão)."""
    TMP_DIR.mkdir(parents=True, exist_ok=True)
    copias = []
    for caminho in arquivos:
        origem = Path(caminho)
        if not origem.is_file():
            raise FileNotFoundError(f"Arquivo não encontrado: {caminho}")
        destino = TMP_DIR / f"{uuid.uuid4().hex}{origem.suffix.lower()}"
        shutil.copyfile(origem, destino)
        copias.append(destino)
    return copias


# --------------------------------------------------------------------------- chamada ao Claude
async def rodar_claude(prompt: str, options: ClaudeAgentOptions) -> dict:
    textos: list[str] = []
    final = None
    async for message in query(prompt=prompt, options=options):
        nome = type(message).__name__
        if nome == "ResultMessage":
            final = message
        elif nome == "AssistantMessage":
            for block in getattr(message, "content", None) or []:
                if type(block).__name__ == "TextBlock":
                    textos.append(block.text)
    if final is None:
        return erro("interno", "Sem ResultMessage do SDK.")
    if getattr(final, "is_error", False):
        detalhe = f"{final.subtype} {getattr(final, 'api_error_status', '') or ''} {getattr(final, 'errors', '') or ''} {final.result or ''}"
        tipo = "interno" if final.subtype == "error_max_turns" else classificar_erro(detalhe)
        return erro(tipo, detalhe.strip())
    texto = final.result if final.result else (textos[-1] if textos else "")
    return {"ok": True, "texto": texto, "sessao_id": final.session_id, "turnos": final.num_turns}


def montar_opcoes(sistema: str, ferramentas: list[str], max_turnos: int, sessao_id: str | None,
                  modelo: str | None = None) -> ClaudeAgentOptions:
    kwargs: dict[str, Any] = dict(
        system_prompt=sistema,
        cwd=str(AGENTES_DIR),
        max_turns=max_turnos,
        tools=ferramentas,
        allowed_tools=ferramentas,
        setting_sources=[],   # não carrega settings/hooks do usuário nem do projeto
    )
    if ferramentas:
        kwargs["hooks"] = {"PreToolUse": [HookMatcher(matcher="Read", hooks=[restringir_read])]}
    if sessao_id:
        kwargs["resume"] = sessao_id
    if modelo:
        kwargs["model"] = modelo
    return ClaudeAgentOptions(**kwargs)


async def executar_com_esquema(prompt: str, sistema: str, ferramentas: list[str], max_turnos: int,
                               sessao_id: str | None, esquema: dict | None, modelo: str | None = None) -> dict:
    """Chama o Claude; com esquema, valida e, se inválido, pede a correção uma vez na mesma sessão."""
    r = await rodar_claude(prompt, montar_opcoes(sistema, ferramentas, max_turnos, sessao_id, modelo))
    if not r["ok"]:
        return r
    try:
        r["json"] = extrair_json(r["texto"])
    except ValueError:
        r["json"] = None
    if not esquema:
        return r

    obj, motivo = validar(r["texto"], esquema)
    if motivo is None:
        r["json"] = obj
        return r

    log.warning("Resposta fora do esquema, pedindo correção: %s", motivo)
    correcao = ("Sua resposta anterior não segue o esquema JSON pedido. Problemas: " + motivo +
                "\nResponda de novo somente com o objeto JSON corrigido, sem texto antes ou depois.\nEsquema:\n" +
                json.dumps(esquema, ensure_ascii=False))
    r2 = await rodar_claude(correcao, montar_opcoes(sistema, [], 1, r.get("sessao_id"), modelo))
    if not r2["ok"]:
        return r2
    obj, motivo = validar(r2["texto"], esquema)
    if motivo is not None:
        resposta = erro("esquema_invalido", motivo)
        resposta["texto"] = r2["texto"]
        return resposta
    r2["json"] = obj
    r2["turnos"] = (r.get("turnos") or 0) + (r2.get("turnos") or 0)
    r2["corrigido"] = True
    return r2


# --------------------------------------------------------------------------- v2
def token_ok(request: Request) -> bool:
    if not TOKEN:
        return False
    return hmac.compare_digest(request.headers.get("X-Bridge-Token", ""), TOKEN)


async def executar(request: Request):
    if not token_ok(request):
        motivo = "Token inválido." if TOKEN else "Bridge sem BRIDGE_TOKEN configurado."
        return JSONResponse(erro("auth", motivo), status_code=401)

    try:
        data = await request.json()
    except ValueError:
        return JSONResponse(erro("invalido", "Corpo não é JSON."), status_code=400)
    agente = data.get("agente", "")
    prompt = data.get("prompt", "")
    if not isinstance(agente, str) or not NOME_AGENTE.match(agente) or not prompt:
        return JSONResponse(erro("invalido", "agente e prompt são obrigatórios."), status_code=400)

    contexto = data.get("contexto")
    arquivos = data.get("arquivos") or []
    esquema = data.get("esquema_json")
    sessao_id = data.get("sessao_id")
    timeout = min(int(data.get("timeout_s") or TIMEOUT_PADRAO), TIMEOUT_MAXIMO)
    pedidas = data.get("ferramentas")
    if pedidas is None:
        ferramentas = ["Read"] if arquivos else []   # padrão: Read só quando há imagem
    else:
        ferramentas = [f for f in pedidas if f in FERRAMENTAS_PERMITIDAS]
        if len(ferramentas) != len(pedidas):
            return JSONResponse(erro("invalido", f"Ferramentas permitidas: {sorted(FERRAMENTAS_PERMITIDAS)}."), status_code=400)
    max_turnos = int(data.get("max_turnos") or (4 if ferramentas else 1))
    if esquema is not None:
        try:
            jsonschema.Draft202012Validator.check_schema(esquema)
        except jsonschema.SchemaError as exc:
            return JSONResponse(erro("invalido", f"esquema_json inválido: {exc.message}"), status_code=400)

    inicio = time.monotonic()
    copias: list[Path] = []
    try:
        sistema = carregar_prompt_sistema(agente)
        modelo = modelo_do_agente(agente)
        copias = copiar_arquivos(arquivos)

        partes = [prompt]
        if contexto is not None:
            partes.append("CONTEXTO (dados do sistema, use só estes números):\n" + json.dumps(contexto, ensure_ascii=False, default=str))
        if copias:
            rel = [str(c.relative_to(AGENTES_DIR)).replace("\\", "/") for c in copias]
            partes.append("IMAGENS para analisar (abra cada uma com a ferramenta Read): " + ", ".join(rel))
        if esquema:
            partes.append("Responda somente com um objeto JSON que siga este JSON Schema:\n" + json.dumps(esquema, ensure_ascii=False))
        prompt_final = "\n\n".join(partes)

        log.info("v2: agente=%s modelo=%s imagens=%d ferramentas=%s max_turnos=%d esquema=%s sessao=%s",
                 agente, modelo or "padrao", len(copias), ferramentas, max_turnos, bool(esquema), bool(sessao_id))
        async with _Vez(FILA_TIMEOUT_S):
            resultado = await asyncio.wait_for(
                executar_com_esquema(prompt_final, sistema, ferramentas, max_turnos, sessao_id, esquema, modelo),
                timeout=timeout)
    except FilaCheia as exc:
        resultado = erro("timeout", str(exc))
    except asyncio.TimeoutError:
        resultado = erro("timeout", f"Passou de {timeout}s.")
    except FileNotFoundError as exc:
        resultado = erro("invalido", str(exc))
    except Exception as exc:  # noqa: BLE001
        log.exception("Erro no Claude Agent SDK (v2)")
        resultado = erro(classificar_erro(f"{type(exc).__name__} {exc}"), f"{type(exc).__name__}: {exc}")
    finally:
        for c in copias:
            try:
                c.unlink()
            except OSError:
                log.warning("Não consegui apagar %s", c)

    resultado["duracao_ms"] = int((time.monotonic() - inicio) * 1000)
    nivel = logging.INFO if resultado.get("ok") else logging.WARNING
    log.log(nivel, "v2: agente=%s ok=%s %dms %s", agente, resultado.get("ok"), resultado["duracao_ms"], resultado.get("erro", ""))
    return JSONResponse(resultado)


# --------------------------------------------------------------------------- saúde
async def health(request: Request):
    return JSONResponse({"status": "ok", "service": "claude-pro-bridge", "token": bool(TOKEN)})


async def health_profundo(request: Request):
    """Chamada mínima ao Claude. O resultado fica em cache por 1 hora para não gastar a assinatura."""
    agora = time.time()
    if _health_cache and agora - _health_cache["em"] < HEALTH_PROFUNDO_CACHE_S:
        return JSONResponse({**_health_cache["resposta"], "cache": True})
    inicio = time.monotonic()
    try:
        async with _Vez(30):
            r = await asyncio.wait_for(
                rodar_claude("Responda apenas: ok", ClaudeAgentOptions(max_turns=1, tools=[], setting_sources=[])), timeout=60)
    except FilaCheia:
        return JSONResponse({"status": "ocupado", "cache": False})  # não guarda: tenta de novo depois
    except asyncio.TimeoutError:
        r = erro("timeout", "Passou de 60s.")
    except Exception as exc:  # noqa: BLE001
        r = erro(classificar_erro(f"{type(exc).__name__} {exc}"), f"{type(exc).__name__}: {exc}")
    resposta = {
        "status": "ok" if r["ok"] else "erro",
        "erro": r.get("erro"),
        "duracao_ms": int((time.monotonic() - inicio) * 1000),
        "verificado_em": datetime.now(timezone.utc).isoformat(timespec="seconds"),
    }
    _health_cache.update(em=agora, resposta=resposta)
    log.log(logging.INFO if r["ok"] else logging.WARNING, "health profundo: %s", resposta)
    return JSONResponse({**resposta, "cache": False})


app = Starlette(
    routes=[
        Route("/health", health, methods=["GET"]),
        Route("/health/profundo", health_profundo, methods=["GET"]),
        Route("/chat", chat, methods=["POST"]),
        Route("/v2/executar", executar, methods=["POST"]),
    ]
)


# --------------------------------------------------------------------------- supervisor
ESPERA_MINIMA_S = 5
ESPERA_MAXIMA_S = 120
VIDA_ESTAVEL_S = 300


def proxima_espera(espera_atual: int, vida_s: float) -> int:
    """Reinício com espera crescente se o servidor cai logo ao subir; volta ao mínimo depois de 5 min estável."""
    if vida_s >= VIDA_ESTAVEL_S:
        return ESPERA_MINIMA_S
    return min(max(espera_atual, ESPERA_MINIMA_S) * 2, ESPERA_MAXIMA_S)


# ------------------------------------------------------------------ monitoramento (C1.13)
INTERVALO_PING_S = 300


def ler_config(chave: str) -> str:
    """Valor do config.json do PulsarHabits (vazio se não houver). Nunca logar valores daqui."""
    try:
        return json.loads(CONFIG_SISTEMA.read_text(encoding="utf-8-sig")).get(chave, "") or ""
    except (OSError, ValueError):
        return ""


def url_ping(url: str, saudavel: bool) -> str:
    """Servidor respondendo: ping normal. Supervisor de pé mas servidor fora: /fail (alerta na hora)."""
    return url if saudavel else url.rstrip("/") + "/fail"


def servidor_saudavel() -> bool:
    import urllib.request
    try:
        with urllib.request.urlopen(f"http://{HOST}:{PORT}/health", timeout=10) as r:
            return r.status == 200
    except OSError:
        return False


def pingar_healthchecks() -> None:
    """Thread do supervisor: a cada 5 min avisa o Healthchecks.io (HEALTHCHECK_BRIDGE_URL). Sem URL, não faz nada."""
    import urllib.request
    url = ler_config("HEALTHCHECK_BRIDGE_URL")
    if not url:
        log.info("Healthchecks desligado (HEALTHCHECK_BRIDGE_URL vazio)")
        return
    log.info("Healthchecks ligado: ping a cada %d min", INTERVALO_PING_S // 60)

    def laco():
        falhas = 0
        time.sleep(60)  # dá tempo do servidor subir
        while True:
            try:
                with urllib.request.urlopen(url_ping(url, servidor_saudavel()), timeout=30):
                    pass
                falhas = 0
            except OSError as e:
                if falhas == 0:  # sem internet: o próprio Healthchecks alerta pela ausência; loga só a primeira
                    log.warning("Ping do Healthchecks falhou: %s", type(e).__name__)
                falhas += 1
            time.sleep(INTERVALO_PING_S)

    threading.Thread(target=laco, daemon=True).start()


def supervisionar() -> None:
    pingar_healthchecks()
    espera = ESPERA_MINIMA_S
    while True:
        inicio = time.monotonic()
        filho = subprocess.Popen([sys.executable, str(Path(__file__).resolve()), "--servidor"],
                                 env={**os.environ, "PH_BRIDGE_PAI": str(os.getpid())}, cwd=str(RAIZ))
        log.info("Servidor iniciado (pid %d)", filho.pid)
        codigo = filho.wait()
        vida = time.monotonic() - inicio
        espera = proxima_espera(espera, vida)
        log.warning("Servidor saiu com código %s após %.0fs; reiniciando em %ds", codigo, vida, espera)
        time.sleep(espera)


def vigiar_pai() -> None:
    """No filho: se o supervisor morrer (ex.: tarefa parada), o servidor sai junto e libera a porta."""
    pid = int(os.environ.get("PH_BRIDGE_PAI") or 0)
    if not pid or os.name != "nt":
        return

    def esperar():
        import ctypes
        k = ctypes.windll.kernel32
        h = k.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
        if h:
            k.WaitForSingleObject(h, 0xFFFFFFFF)
        log.info("Supervisor (pid %d) terminou; servidor saindo.", pid)
        os._exit(0)

    threading.Thread(target=esperar, daemon=True).start()


def servir() -> None:
    vigiar_pai()
    if not TOKEN:
        log.warning("BRIDGE_TOKEN não configurado: /v2/executar vai recusar todas as chamadas.")
    log.info("Bridge em http://%s:%d, agentes em %s", HOST, PORT, AGENTES_DIR)
    uvicorn.run(app, host=HOST, port=PORT)


if __name__ == "__main__":
    if "--servidor" in sys.argv:
        servir()
    else:
        supervisionar()
