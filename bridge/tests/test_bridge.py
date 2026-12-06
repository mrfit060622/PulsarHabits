import asyncio
import pathlib
import sys

import pytest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))
import claude_bridge as b  # noqa: E402
from claude_agent_sdk import ResultMessage  # noqa: E402
from starlette.testclient import TestClient  # noqa: E402

TOKEN = "token-de-teste"
H = {"X-Bridge-Token": TOKEN}

ESQUEMA = {
    "type": "object",
    "required": ["nota"],
    "properties": {"nota": {"type": "integer", "minimum": 0, "maximum": 10}},
}


@pytest.fixture(autouse=True)
def token(monkeypatch):
    monkeypatch.setattr(b, "TOKEN", TOKEN)
    b._health_cache.clear()


def fake_result(**kw):
    base = dict(subtype="success", duration_ms=1, duration_api_ms=1, is_error=False, num_turns=1,
                session_id="s1", result='{"itens": []}')
    base.update(kw)
    return ResultMessage(**base)


def fake_query(respostas, chamadas):
    """Cada chamada ao SDK devolve a próxima resposta da lista (ResultMessage ou exceção)."""
    fila = list(respostas)

    async def q(prompt, options):
        chamadas.append({"prompt": prompt, "options": options})
        r = fila.pop(0)
        if isinstance(r, Exception):
            raise r
        yield r
    return q


def post(json, headers=H):
    return TestClient(b.app).post("/v2/executar", json=json, headers=headers)


# ------------------------------------------------------------------ básico
def test_ok_com_imagem(tmp_path, monkeypatch):
    img = tmp_path / "p.jpg"
    img.write_bytes(b"x")
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result()], cap))
    d = post({"agente": "nutricao", "prompt": "estime", "arquivos": [str(img)], "contexto": {"meta": 2000}}).json()
    assert d["ok"] and d["texto"] == '{"itens": []}' and d["json"] == {"itens": []} and d["sessao_id"] == "s1"
    o = cap[0]["options"]
    assert o.allowed_tools == ["Read"] and "_tmp/" in cap[0]["prompt"] and "CONTEXTO" in cap[0]["prompt"]
    assert "especialista em nutrição" in o.system_prompt
    assert "PreToolUse" in o.hooks  # Read restrito à pasta de mídia
    assert not any(b.TMP_DIR.glob("*.jpg"))  # cópia apagada


def test_sem_imagem_sem_ferramentas_e_retomada_de_sessao(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result(result="oi")], cap))
    d = post({"agente": "geral", "prompt": "oi", "sessao_id": "abc"}).json()
    assert d["ok"] and d["json"] is None
    o = cap[0]["options"]
    assert o.tools == [] and o.resume == "abc" and o.max_turns == 1


def test_ferramenta_nao_permitida():
    r = post({"agente": "geral", "prompt": "oi", "ferramentas": ["Bash"]})
    assert r.status_code == 400 and r.json()["erro"]["tipo"] == "invalido"


def test_agente_invalido():
    r = post({"agente": "../x", "prompt": "oi"})
    assert r.status_code == 400


def test_agente_inexistente():
    d = post({"agente": "naoexiste", "prompt": "oi"}).json()
    assert d["erro"]["tipo"] == "invalido"


# ------------------------------------------------------------------ token
def test_sem_token_recusa():
    r = post({"agente": "geral", "prompt": "oi"}, headers={})
    assert r.status_code == 401 and r.json()["erro"]["tipo"] == "auth"


def test_token_errado_recusa():
    assert post({"agente": "geral", "prompt": "oi"}, headers={"X-Bridge-Token": "x"}).status_code == 401


def test_bridge_sem_token_configurado_recusa_tudo(monkeypatch):
    monkeypatch.setattr(b, "TOKEN", "")
    r = post({"agente": "geral", "prompt": "oi"}, headers={"X-Bridge-Token": ""})
    assert r.status_code == 401 and "sem BRIDGE_TOKEN" in r.json()["erro"]["mensagem"]


def test_health_nao_exige_token():
    d = TestClient(b.app).get("/health").json()
    assert d["status"] == "ok" and d["token"] is True


# ------------------------------------------------------------------ erros
@pytest.mark.parametrize("texto,tipo", [
    ("usage limit reached", "limite"),
    ("API Error: 429 rate_limit_error", "limite"),
    ("Invalid API key · Please run /login", "login"),
    ("OAuth token has expired", "login"),
    ("API Error: 401 authentication_error", "login"),
    ("Request timed out", "timeout"),
    ("APIConnectionError: Connection error.", "rede"),
    ("getaddrinfo ENOTFOUND api.anthropic.com", "rede"),
    ("algo estranho", "interno"),
    ("", "interno"),
])
def test_classificacao_de_erro(texto, tipo):
    assert b.classificar_erro(texto) == tipo


def test_erro_do_sdk_vira_ok_false_com_tipo(monkeypatch):
    monkeypatch.setattr(b, "query", fake_query(
        [fake_result(is_error=True, subtype="error_during_execution", result="usage limit reached")], []))
    d = post({"agente": "geral", "prompt": "oi"}).json()
    assert d["ok"] is False and d["erro"]["tipo"] == "limite"


def test_excecao_de_rede_nao_trava(monkeypatch):
    monkeypatch.setattr(b, "query", fake_query([ConnectionError("Connection refused")], []))
    d = post({"agente": "geral", "prompt": "oi"}).json()
    assert d["ok"] is False and d["erro"]["tipo"] == "rede"


def test_timeout_da_chamada(monkeypatch):
    async def lenta(prompt, options):
        await asyncio.sleep(5)
        yield fake_result()
    monkeypatch.setattr(b, "query", lenta)
    d = post({"agente": "geral", "prompt": "oi", "timeout_s": 1}).json()
    assert d["ok"] is False and d["erro"]["tipo"] == "timeout"


def test_fila_ocupada_devolve_timeout(monkeypatch):
    async def cenario():
        await b._semaforo.acquire()  # outra chamada em andamento
        try:
            async with b._Vez(0.05):
                pass
        finally:
            b._semaforo.release()
    with pytest.raises(b.FilaCheia):
        asyncio.run(cenario())


# ------------------------------------------------------------------ esquema
@pytest.mark.parametrize("texto,esperado", [
    ('{"nota": 7}', {"nota": 7}),
    ('```json\n{"nota": 7}\n```', {"nota": 7}),
    ('Segue: {"nota": 7} pronto', {"nota": 7}),
])
def test_extrair_json(texto, esperado):
    assert b.extrair_json(texto) == esperado


def test_extrair_json_sem_objeto():
    with pytest.raises(ValueError):
        b.extrair_json("sem json aqui")


def test_validar_aponta_o_campo():
    obj, motivo = b.validar('{"nota": 12}', ESQUEMA)
    assert obj is None and "nota" in motivo


def test_esquema_valido_de_primeira(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result(result='{"nota": 8}')], cap))
    d = post({"agente": "geral", "prompt": "corrija", "esquema_json": ESQUEMA}).json()
    assert d["ok"] and d["json"] == {"nota": 8} and len(cap) == 1
    assert "JSON Schema" in cap[0]["prompt"]


def test_esquema_invalido_pede_correcao_uma_vez(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query(
        [fake_result(result='{"nota": "sete"}'), fake_result(result='{"nota": 7}', session_id="s1")], cap))
    d = post({"agente": "geral", "prompt": "corrija", "esquema_json": ESQUEMA}).json()
    assert d["ok"] and d["json"] == {"nota": 7} and d["corrigido"] is True
    assert len(cap) == 2 and cap[1]["options"].resume == "s1" and "nota" in cap[1]["prompt"]


def test_esquema_invalido_duas_vezes(monkeypatch):
    monkeypatch.setattr(b, "query", fake_query(
        [fake_result(result="não sei"), fake_result(result='{"nota": 99}')], []))
    d = post({"agente": "geral", "prompt": "corrija", "esquema_json": ESQUEMA}).json()
    assert d["ok"] is False and d["erro"]["tipo"] == "esquema_invalido" and d["texto"] == '{"nota": 99}'


def test_esquema_mal_formado_e_recusado():
    r = post({"agente": "geral", "prompt": "x", "esquema_json": {"type": "objeto"}})
    assert r.status_code == 400 and "esquema_json" in r.json()["erro"]["mensagem"]


# ------------------------------------------------------------------ Read restrito
def test_read_so_na_pasta_de_midia():
    assert b.caminho_permitido(str(b.TMP_DIR / "abc.jpg"))
    assert b.caminho_permitido("_tmp/abc.jpg")
    assert not b.caminho_permitido(str(b.AGENTES_DIR / "CLAUDE.md"))
    assert not b.caminho_permitido("_tmp/../../bridge/claude_bridge.py")
    assert not b.caminho_permitido("C:/Users/Admin/AppData/Local/PulsarHabits/config.json")
    assert not b.caminho_permitido("")


def test_hook_nega_read_fora_da_pasta():
    negado = asyncio.run(b.restringir_read({"tool_input": {"file_path": "C:/Windows/win.ini"}}, None, None))
    assert negado["hookSpecificOutput"]["permissionDecision"] == "deny"
    assert asyncio.run(b.restringir_read({"tool_input": {"file_path": str(b.TMP_DIR / "a.jpg")}}, None, None)) == {}


# ------------------------------------------------------------------ health profundo
def test_health_profundo_usa_cache(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result(result="ok")], cap))
    c = TestClient(b.app)
    d1 = c.get("/health/profundo").json()
    d2 = c.get("/health/profundo").json()
    assert d1["status"] == "ok" and d1["cache"] is False
    assert d2["cache"] is True and len(cap) == 1


def test_health_profundo_com_erro(monkeypatch):
    monkeypatch.setattr(b, "query", fake_query([fake_result(is_error=True, subtype="error_during_execution",
                                                            result="Please run /login")], []))
    d = TestClient(b.app).get("/health/profundo").json()
    assert d["status"] == "erro" and d["erro"]["tipo"] == "login"


# ------------------------------------------------------------------ supervisor
@pytest.mark.parametrize("atual,vida,esperada", [
    (5, 2, 10),       # caiu logo: dobra
    (60, 2, 120),
    (120, 2, 120),    # teto
    (120, 600, 5),    # ficou estável: volta ao mínimo
])
def test_espera_do_supervisor(atual, vida, esperada):
    assert b.proxima_espera(atual, vida) == esperada


# ------------------------------------------------------------------ monitoramento (C1.13)
def test_ping_normal_ou_fail():
    assert b.url_ping("https://hc-ping.com/abc", True) == "https://hc-ping.com/abc"
    assert b.url_ping("https://hc-ping.com/abc/", False) == "https://hc-ping.com/abc/fail"


def test_sem_url_nao_pinga(monkeypatch):
    monkeypatch.setattr(b, "ler_config", lambda chave: "")
    iniciadas = []
    monkeypatch.setattr(b.threading, "Thread", lambda *a, **k: iniciadas.append(k) or type("T", (), {"start": lambda self: None})())
    b.pingar_healthchecks()
    assert iniciadas == []


# ------------------------------------------------------------------ modelo por agente (ADR 0004)
def test_modelo_do_cabecalho(tmp_path, monkeypatch):
    (tmp_path / "agents").mkdir()
    (tmp_path / "agents" / "rapido.md").write_text("---\nname: rapido\nmodel: haiku\ntools: []\n---\nCorpo", encoding="utf-8")
    (tmp_path / "agents" / "normal.md").write_text("---\nname: normal\n---\nCorpo com model: falso", encoding="utf-8")
    monkeypatch.setattr(b, "AGENTES_DIR", tmp_path)
    assert b.modelo_do_agente("rapido") == "haiku"
    assert b.modelo_do_agente("normal") is None
    assert b.modelo_do_agente("inexistente") is None


def test_roteador_roda_no_modelo_do_arquivo(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result(result='{"dominio":"geral","intencao":"conversa","confianca":0.9}')], cap))
    d = post({"agente": "roteador", "prompt": "oi, tudo bem?"}).json()
    assert d["ok"]
    assert cap[0]["options"].model == "haiku"


def test_agente_sem_modelo_usa_padrao(monkeypatch):
    cap = []
    monkeypatch.setattr(b, "query", fake_query([fake_result(result="oi")], cap))
    assert post({"agente": "geral", "prompt": "oi"}).json()["ok"]
    assert cap[0]["options"].model is None


# ------------------------------------------------------------------ perfil local fora do repositório (ADR 0005)
def test_perfil_local_entra_no_prompt_e_e_opcional(tmp_path, monkeypatch):
    (tmp_path / "CLAUDE.md").write_text("Regras comuns", encoding="utf-8")
    (tmp_path / "agents").mkdir()
    (tmp_path / "agents" / "geral.md").write_text("---\nname: geral\n---\nCorpo do agente", encoding="utf-8")
    monkeypatch.setattr(b, "AGENTES_DIR", tmp_path)

    monkeypatch.setattr(b, "PERFIL", tmp_path / "nao-existe.md")
    assert b.carregar_prompt_sistema("geral") == "Regras comuns\n\nCorpo do agente"

    perfil = tmp_path / "perfil.md"
    perfil.write_text("﻿Nome: Fulano, 30 anos", encoding="utf-8")
    monkeypatch.setattr(b, "PERFIL", perfil)
    assert b.carregar_prompt_sistema("geral") == "Regras comuns\n\n## Perfil do usuário\nNome: Fulano, 30 anos\n\nCorpo do agente"
