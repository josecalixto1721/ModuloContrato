using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModuloContrato.Docx
{
    // Preenche as tags {{NOME_TAG}} de uma minuta DOCX com os valores do contrato.
    //
    // Procura no corpo, nos cabeçalhos, nos rodapés e nas notas. O Word costuma dividir o texto que
    // a pessoa digita em vários trechos (runs), então uma tag pode estar espalhada por eles; o
    // preenchimento junta o texto do parágrafo para achar a tag e depois troca só os trechos dela.
    //
    // Como no modelo HTML: o nome da tag não diferencia maiúsculas de minúsculas, e tag sem valor
    // some do documento.
    public static class PreenchedorDocx
    {
        private static readonly Regex Tag = new Regex(@"\{\{\s*([A-Za-z0-9_][A-Za-z0-9_ ]*?)\s*\}\}");

        private static readonly Regex TagDoModeloHtml = new Regex(@"<\s*([A-Za-z0-9_]+)\s*>\s*</\s*\1\s*>", RegexOptions.IgnoreCase);

        // A4 com margens de 2 cm, para quando a minuta não informar o tamanho da página
        private const int LarguraUtilPadrao = 9638;

        public static byte[] Preencher(byte[] minuta, IDictionary<string, string> valores)
        {
            if (minuta == null || minuta.Length == 0)
                throw new ArgumentException("A minuta DOCX está vazia.", nameof(minuta));

            var valoresPorTag = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var valor in valores ?? new Dictionary<string, string>())
                valoresPorTag[valor.Key.Trim()] = valor.Value;

            using (var memoria = new MemoryStream())
            {
                memoria.Write(minuta, 0, minuta.Length);

                using (var documento = WordprocessingDocument.Open(memoria, true))
                {
                    var principal = documento.MainDocumentPart;
                    if (principal?.Document?.Body == null)
                        throw new InvalidOperationException("O arquivo da minuta não tem o corpo de um documento do Word.");

                    var contexto = new Contexto(valoresPorTag, LarguraUtil(principal.Document.Body));

                    PreencherRaiz(principal.Document.Body, contexto);
                    foreach (var cabecalho in principal.HeaderParts) PreencherRaiz(cabecalho.Header, contexto);
                    foreach (var rodape in principal.FooterParts) PreencherRaiz(rodape.Footer, contexto);
                    if (principal.FootnotesPart != null) PreencherRaiz(principal.FootnotesPart.Footnotes, contexto);
                    if (principal.EndnotesPart != null) PreencherRaiz(principal.EndnotesPart.Endnotes, contexto);
                }

                return memoria.ToArray();
            }
        }

        private static void PreencherRaiz(OpenXmlElement raiz, Contexto contexto)
        {
            if (raiz == null) return;

            // Lista fechada antes: a troca por tabela cria e remove parágrafos durante o percurso
            foreach (var paragrafo in raiz.Descendants<Paragraph>().ToList())
            {
                if (paragrafo.Parent != null) PreencherParagrafo(paragrafo, contexto);
            }
        }

        private static void PreencherParagrafo(Paragraph paragrafo, Contexto contexto)
        {
            int inicioBusca = 0;

            while (true)
            {
                string texto = string.Concat(TextosDoParagrafo(paragrafo).Select(t => t.Text));
                if (inicioBusca >= texto.Length) return;

                var tag = Tag.Match(texto, inicioBusca);
                if (!tag.Success) return;

                int inicio = tag.Index;
                int fim = tag.Index + tag.Length;

                // Deixa a tag em runs só dela, para trocar sem mexer no texto em volta
                Separar(paragrafo, fim);
                Separar(paragrafo, inicio);
                var runsDaTag = RunsNoIntervalo(paragrafo, inicio, fim);
                if (runsDaTag.Count == 0)
                {
                    inicioBusca = fim;
                    continue;
                }

                string valor;
                contexto.Valores.TryGetValue(tag.Groups[1].Value.Trim(), out valor);
                valor = ResolverTagsAninhadas(valor, contexto.Valores, 0);

                var formatacao = runsDaTag[0].RunProperties?.CloneNode(true) as RunProperties;
                var conversor = new ConversorHtmlDocx(formatacao, PropriedadesParaConteudo(paragrafo), contexto.LarguraUtil);

                if (ConversorHtmlDocx.TemBloco(valor))
                {
                    var blocos = conversor.ConverterBlocos(valor);
                    if (blocos.Count > 0)
                    {
                        SubstituirPorBlocos(paragrafo, runsDaTag, blocos, contexto);
                        return;
                    }
                    valor = string.Empty;
                }

                var trecho = conversor.ConverterTrecho(valor);
                foreach (var elemento in trecho) runsDaTag[0].InsertBeforeSelf(elemento);
                foreach (var run in runsDaTag) run.Remove();

                // Continua depois do valor: assim um valor que contenha "{{...}}" não é preenchido de novo
                inicioBusca = inicio + trecho.Sum(e => e.Descendants<Text>().Sum(t => t.Text.Length));
            }
        }

        // Alguns valores trazem outras tags dentro, no formato do modelo HTML (<nome></nome>):
        // o texto de pagamento, por exemplo, monta "<ENTRADA_VALOR_ENTRADA></ENTRADA_VALOR_ENTRADA>".
        // Troca cada uma pelo valor dela. Só mexe nos nomes que são tags; HTML de verdade, como uma
        // célula vazia "<td></td>", fica como está.
        private static string ResolverTagsAninhadas(string valor, Dictionary<string, string> valores, int profundidade)
        {
            if (string.IsNullOrEmpty(valor) || profundidade > 5 || valor.IndexOf("</", StringComparison.Ordinal) < 0) return valor;

            return TagDoModeloHtml.Replace(valor, encontrada =>
            {
                string interno;
                return valores.TryGetValue(encontrada.Groups[1].Value, out interno)
                    ? ResolverTagsAninhadas(interno, valores, profundidade + 1)
                    : encontrada.Value;
            });
        }

        // Valor com parágrafos ou tabelas não cabe dentro de um parágrafo do Word: o parágrafo é
        // dividido na tag, o conteúdo entra entre as duas partes e o que vinha depois da tag segue
        // num parágrafo novo, com a mesma formatação.
        private static void SubstituirPorBlocos(Paragraph paragrafo, List<Run> runsDaTag, List<OpenXmlElement> blocos, Contexto contexto)
        {
            var depois = new Paragraph();
            if (paragrafo.ParagraphProperties != null)
                depois.ParagraphProperties = (ParagraphProperties)paragrafo.ParagraphProperties.CloneNode(true);

            var ultimoDaTag = FilhoDireto(paragrafo, runsDaTag[runsDaTag.Count - 1]);
            foreach (var elemento in ultimoDaTag.ElementsAfter().ToList())
            {
                elemento.Remove();
                depois.Append(elemento);
            }
            foreach (var run in runsDaTag) run.Remove();

            // A quebra de seção pertence ao último parágrafo do trecho, que agora é o "depois"
            paragrafo.ParagraphProperties?.RemoveAllChildren<SectionProperties>();

            OpenXmlElement ultimo = paragrafo;
            foreach (var bloco in blocos)
            {
                ultimo.InsertAfterSelf(bloco);
                ultimo = bloco;
            }
            ultimo.InsertAfterSelf(depois);

            if (PodeRemover(paragrafo)) paragrafo.Remove();

            if (PodeRemover(depois) && depois.ParagraphProperties?.GetFirstChild<SectionProperties>() == null)
            {
                depois.Remove();
                GarantirParagrafoDepoisDaTabela(ultimo);
            }
            else
            {
                PreencherParagrafo(depois, contexto);
            }
        }

        // Parágrafo que ficou sem conteúdo depois da divisão. Fica se tiver numeração (o número da
        // cláusula aparece mesmo sem texto) ou marcador, para não quebrar o par início/fim.
        private static bool PodeRemover(Paragraph paragrafo)
        {
            if (paragrafo.ParagraphProperties?.NumberingProperties != null) return false;
            if (paragrafo.Descendants<BookmarkStart>().Any() || paragrafo.Descendants<BookmarkEnd>().Any()) return false;

            return !paragrafo.Descendants<Run>()
                .SelectMany(r => r.ChildElements)
                .Any(e => !(e is RunProperties) && !(e is Text && ((Text)e).Text.Length == 0));
        }

        // O Word exige um parágrafo depois de uma tabela no fim de célula, de cabeçalho ou do corpo.
        private static void GarantirParagrafoDepoisDaTabela(OpenXmlElement ultimo)
        {
            var proximo = ultimo.NextSibling();
            if (ultimo is Table && (proximo == null || proximo is SectionProperties))
                ultimo.InsertAfterSelf(new Paragraph());
        }

        // Formatação do parágrafo para o conteúdo novo: a mesma do parágrafo da tag, sem a quebra de
        // seção e sem a numeração (senão cada parágrafo do valor viraria um item da lista).
        private static ParagraphProperties PropriedadesParaConteudo(Paragraph paragrafo)
        {
            if (paragrafo.ParagraphProperties == null) return null;

            var propriedades = (ParagraphProperties)paragrafo.ParagraphProperties.CloneNode(true);
            propriedades.RemoveAllChildren<SectionProperties>();
            propriedades.NumberingProperties = null;
            return propriedades;
        }

        #region Localização da tag no parágrafo

        // Textos do parágrafo, na ordem. Ignora os parágrafos de caixas de texto que estão dentro
        // dele: esses são preenchidos à parte.
        private static List<Text> TextosDoParagrafo(Paragraph paragrafo)
        {
            return paragrafo.Descendants<Text>()
                .Where(t => t.Ancestors<Paragraph>().FirstOrDefault() == paragrafo)
                .ToList();
        }

        // Garante que exista divisão entre runs exatamente na posição informada do texto do parágrafo.
        private static void Separar(Paragraph paragrafo, int posicao)
        {
            int acumulado = 0;
            Text ultimoComTexto = null;

            foreach (var texto in TextosDoParagrafo(paragrafo))
            {
                int tamanho = texto.Text.Length;
                if (tamanho == 0) continue;

                if (posicao >= acumulado && posicao < acumulado + tamanho)
                {
                    SepararRun(texto, posicao - acumulado);
                    return;
                }

                acumulado += tamanho;
                ultimoComTexto = texto;
            }

            // Posição no fim do parágrafo
            if (ultimoComTexto != null) SepararRun(ultimoComTexto, ultimoComTexto.Text.Length);
        }

        // Divide o run do texto no caractere informado: o que vem a partir dele (e o resto do run)
        // vai para um run novo logo em seguida, com a mesma formatação.
        private static void SepararRun(Text texto, int posicao)
        {
            var run = texto.Parent as Run;
            if (run == null) return;

            bool temAntes = posicao > 0 || texto.ElementsBefore().Any(e => !(e is RunProperties));
            bool temDepois = posicao < texto.Text.Length || texto.ElementsAfter().Any();
            if (!temAntes || !temDepois) return;

            var mover = new List<OpenXmlElement>();
            if (posicao == 0)
            {
                mover.Add(texto);
            }
            else if (posicao < texto.Text.Length)
            {
                mover.Add(new Text(texto.Text.Substring(posicao)) { Space = SpaceProcessingModeValues.Preserve });
                texto.Text = texto.Text.Substring(0, posicao);
                texto.Space = SpaceProcessingModeValues.Preserve;
            }
            mover.AddRange(texto.ElementsAfter());

            var novoRun = new Run();
            if (run.RunProperties != null) novoRun.Append(run.RunProperties.CloneNode(true));
            foreach (var elemento in mover)
            {
                if (elemento.Parent != null) elemento.Remove();
                novoRun.Append(elemento);
            }
            run.InsertAfterSelf(novoRun);
        }

        private static List<Run> RunsNoIntervalo(Paragraph paragrafo, int inicio, int fim)
        {
            var runs = new List<Run>();
            int acumulado = 0;

            foreach (var texto in TextosDoParagrafo(paragrafo))
            {
                int tamanho = texto.Text.Length;
                var run = texto.Parent as Run;
                if (tamanho > 0 && acumulado >= inicio && acumulado + tamanho <= fim && run != null && !runs.Contains(run))
                    runs.Add(run);
                acumulado += tamanho;
            }

            return runs;
        }

        private static OpenXmlElement FilhoDireto(Paragraph paragrafo, OpenXmlElement elemento)
        {
            while (elemento.Parent != null && elemento.Parent != paragrafo) elemento = elemento.Parent;
            return elemento;
        }

        #endregion

        private static int LarguraUtil(Body corpo)
        {
            var secao = corpo.Elements<SectionProperties>().LastOrDefault() ?? corpo.Descendants<SectionProperties>().LastOrDefault();
            var pagina = secao?.GetFirstChild<PageSize>();
            var margens = secao?.GetFirstChild<PageMargin>();
            if (pagina?.Width == null || margens == null) return LarguraUtilPadrao;

            long largura = (long)pagina.Width.Value - (margens.Left?.Value ?? 0) - (margens.Right?.Value ?? 0);
            return largura > 0 ? (int)largura : LarguraUtilPadrao;
        }

        private class Contexto
        {
            public Contexto(Dictionary<string, string> valores, int larguraUtil)
            {
                Valores = valores;
                LarguraUtil = larguraUtil;
            }

            public Dictionary<string, string> Valores { get; private set; }
            public int LarguraUtil { get; private set; }
        }
    }
}
