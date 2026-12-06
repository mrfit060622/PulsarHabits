using System.Text.Json.Nodes;

namespace PulsarHabits.IA;

/// <summary>
/// JSON Schema (draft 2020-12) de cada tarefa que devolve JSON. O bridge confere a resposta e,
/// se vier fora do formato, pede correção uma vez na mesma sessão (bridge/README.md).
/// Os nomes seguem as classes de contrato em snake_case; o teste EsquemasTests confere que não divergem.
/// Só o essencial é obrigatório: campo extra não reprova, para não gastar chamada à toa.
/// </summary>
public static class Esquemas
{
    /// <summary>Monta o esquema trocando os trechos repetidos ("@TEXTO", "@NUM", "@TERMO").</summary>
    private static JsonNode P(string json) => JsonNode.Parse(json
        .Replace("\"@TERMO\"", Termo)
        .Replace("\"@TEXTO\"", Texto)
        .Replace("\"@NUM\"", Numero))!;

    private const string Texto = """{"type":["string","null"]}""";
    private const string Numero = """{"type":"number","minimum":0}""";

    private const string Termo = """
        {"type":"object","required":["termo","significado"],
         "properties":{"termo":{"type":"string","minLength":1},"significado":{"type":"string","minLength":1},"exemplo":"@TEXTO"}}
        """;

    /// <summary>nutricao: estimar refeição (foto e/ou texto) → <see cref="Nutricao.EstimativaRefeicao"/>.</summary>
    public static JsonNode EstimativaRefeicao => P("""
        {"type":"object","required":["itens"],
         "properties":{
           "itens":{"type":"array","items":{"type":"object",
             "required":["alimento","gramas_min","gramas_max","kcal_min","kcal_max","proteina_g","carbo_g","gordura_g"],
             "properties":{"alimento":{"type":"string","minLength":1},
               "gramas_min":"@NUM","gramas_max":"@NUM","kcal_min":"@NUM","kcal_max":"@NUM",
               "proteina_g":"@NUM","carbo_g":"@NUM","gordura_g":"@NUM"}}},
           "observacoes":"@TEXTO",
           "confianca":"@TEXTO"}}
        """);

    /// <summary>treino, tarefa comparar_fotos → <see cref="Corpo.AnaliseFotos"/>.</summary>
    public static JsonNode AnaliseFotos => P("""
        {"type":"object","required":["pose","comparada_com","mudancas_visiveis"],
         "properties":{
           "pose":{"enum":["frente","lado","costas","outra"]},
           "comparada_com":{"anyOf":[{"type":"string","pattern":"^\\d{4}-\\d{2}-\\d{2}$"},{"type":"null"}]},
           "mudancas_visiveis":{"type":"array","items":{"type":"string"}},
           "o_que_os_numeros_mostram":"@TEXTO",
           "qualidade_da_foto":"@TEXTO",
           "confianca":"@TEXTO",
           "proximo_passo":"@TEXTO"}}
        """);

    /// <summary>treino, tarefa registrar_treino → <see cref="Treino.TreinoInterpretado"/>.</summary>
    public static JsonNode TreinoInterpretado => P("""
        {"type":"object","required":["exercicios"],
         "properties":{
           "exercicios":{"type":"array","items":{"type":"object","required":["exercicio","grupo","series"],
             "properties":{"exercicio":{"type":"string","minLength":1},"nome_escrito":"@TEXTO","codigo":"@TEXTO",
               "alternativas":{"type":["array","null"],"items":{"type":"string"}},
               "grupo":{"type":"string"},
               "series":{"type":"integer","minimum":1},
               "repeticoes":{"type":["integer","null"],"minimum":1},
               "carga_kg":{"type":["number","null"],"minimum":0}}}},
           "boxe":{"anyOf":[{"type":"null"},{"type":"array","items":{"type":"object","properties":{
             "rounds":{"type":["integer","null"],"minimum":1},
             "minutos_por_round":{"type":["number","null"],"minimum":0},
             "foco":"@TEXTO",
             "esforco_1a10":{"type":["integer","null"],"minimum":1,"maximum":10}}}}]},
           "duracao_min":{"type":["integer","null"],"minimum":0},
           "esforco_1a10":{"type":["integer","null"],"minimum":1,"maximum":10},
           "duvidas":"@TEXTO"}}
        """);

    /// <summary>treino, tarefa gerar_plano → <see cref="Treino.PlanoGerado"/> (C2.10). As regras de volume ficam em RegrasPlano.</summary>
    public static JsonNode PlanoGerado => P("""
        {"type":"object","required":["dias"],
         "properties":{
           "dias":{"type":"array","minItems":7,"maxItems":7,"items":{"type":"object","required":["dia","exercicios"],
             "properties":{
               "dia":{"enum":["seg","ter","qua","qui","sex","sab","dom"]},
               "titulo":"@TEXTO",
               "exercicios":{"type":"array","items":{"type":"object","required":["codigo","series","rep_min","rep_max"],
                 "properties":{"codigo":{"type":"string","minLength":1},
                   "series":{"type":"integer","minimum":1},
                   "rep_min":{"type":"integer","minimum":1},
                   "rep_max":{"type":"integer","minimum":1},
                   "descanso_s":{"type":["integer","null"],"minimum":0}}}},
               "boxe":{"anyOf":[{"type":"null"},{"type":"object","required":["rounds","minutos_por_round"],"properties":{
                 "rounds":{"type":"integer","minimum":1},
                 "minutos_por_round":{"type":"number","minimum":0},
                 "foco":"@TEXTO"}}]}}}},
           "progressao":"@TEXTO",
           "observacoes":"@TEXTO"}}
        """);

    /// <summary>roteador: texto livre → <see cref="IA.Roteamento"/> (ADR 0004).</summary>
    public static JsonNode Roteamento => P("""
        {"type":"object","required":["dominio","intencao","confianca"],
         "properties":{
           "dominio":{"enum":["nutricao","treino","corpo","ingles","sistema","geral"]},
           "intencao":{"enum":["registro","pergunta","conversa"]},
           "confianca":{"type":"number","minimum":0,"maximum":1}}}
        """);

    /// <summary>ingles, tarefa gerar_licao → <see cref="Ingles.LicaoGerada"/>.</summary>
    public static JsonNode LicaoGerada => P("""
        {"type":"object","required":["tema","vocabulario","leitura","perguntas","escrita"],
         "properties":{
           "tema":{"type":"string","minLength":1},
           "vocabulario":{"type":"array","minItems":1,"items":"@TERMO"},
           "leitura":{"type":"string","minLength":1},
           "perguntas":{"type":"array","minItems":1,"items":{"type":"string"}},
           "escrita":{"type":"string","minLength":1},
           "dica":"@TEXTO"}}
        """);

    /// <summary>ingles, tarefa corrigir → <see cref="Ingles.CorrecaoIngles"/>.</summary>
    public static JsonNode CorrecaoIngles => P("""
        {"type":"object","required":["nota","correcoes","cartoes"],
         "properties":{
           "nota":{"type":"integer","minimum":0,"maximum":10},
           "correcoes":{"type":"array","items":{"type":"object","required":["original","corrigido"],
             "properties":{"original":{"type":"string"},"corrigido":{"type":"string"},"explicacao":"@TEXTO"}}},
           "texto_corrigido":"@TEXTO",
           "compreensao":"@TEXTO",
           "comentario":"@TEXTO",
           "cartoes":{"type":"array","maxItems":3,"items":"@TERMO"}}}
        """);
}
