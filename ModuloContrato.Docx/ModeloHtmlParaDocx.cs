using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlAgilityPack;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModuloContrato.Docx
{
    // Converte o modelo antigo (ModeloContrato.HtmlModelo) numa minuta DOCX, que abre no editor da tela
    // Contrato › Edit. A pessoa revisa ali mesmo; ao salvar, a conversão vira a versão 1 da minuta.
    //
    // 1. As tags antigas viram {{NOME}}.
    // 2. O CSS do <style> é copiado para o style de cada elemento, porque o ConversorHtmlDocx só lê esse.
    // 3. Cada "secao" começa em página nova, como no gerador antigo.
    // 4. O ConversorHtmlDocx monta os parágrafos e as tabelas numa página A4.
    public static class ModeloHtmlParaDocx
    {
        // A4 com margens de 2 cm, em twips (1 cm = 567)
        private const int LarguraPagina = 11906;
        private const int AlturaPagina = 16838;
        private const int Margem = 1134;

        // As fontes Humanist 777 dos modelos antigos não existem nos computadores; Calibri é a alternativa
        // que os próprios modelos listam no CSS
        private const string Fonte = "Calibri";

        // Tag do modelo antigo: <NOME></NOME> (o gerador trocava assim, sem diferenciar maiúsculas)
        private static readonly Regex TagAntiga = new Regex(@"<\s*([A-Za-z0-9_]+)\s*>\s*<\s*/\s*\1\s*>", RegexOptions.IgnoreCase);

        // A mesma tag escapada pelo Summernote: &lt;NOME&gt; ou &lt;NOME&gt;&lt;/NOME&gt;
        private static readonly Regex TagEscapada = new Regex(@"&lt;\s*([A-Za-z0-9_]+)\s*&gt;(\s*&lt;\s*/\s*\1\s*&gt;)?", RegexOptions.IgnoreCase);

        private static readonly Regex RegraCss = new Regex(@"([^{}]+)\{([^{}]*)\}");
        private static readonly Regex ComentarioCss = new Regex(@"/\*.*?\*/", RegexOptions.Singleline);

        // Uma parte do seletor: tag, .classe ou tag.classe. Seletor com :, >, +, ~, [ ou # é ignorado.
        private static readonly Regex ParteDoSeletor = new Regex(@"^([a-z][a-z0-9]*)?((\.[\w-]+)*)$", RegexOptions.IgnoreCase);

        public static byte[] Converter(string html, TagsDoContrato tags)
        {
            var documento = new HtmlDocument();
            documento.LoadHtml(PrepararHtml(html, tags));
            var corpo = documento.DocumentNode.SelectSingleNode("//body") ?? documento.DocumentNode;

            var blocos = new ConversorHtmlDocx(null, null, LarguraPagina - 2 * Margem).ConverterBlocos(corpo.OuterHtml);

            using (var memoria = new MemoryStream())
            {
                using (var docx = WordprocessingDocument.Create(memoria, WordprocessingDocumentType.Document))
                {
                    var principal = docx.AddMainDocumentPart();

                    // Fonte, tamanho e espaçamento padrão do documento; o CSS do modelo muda por cima
                    principal.AddNewPart<StyleDefinitionsPart>().Styles = new Styles(new DocDefaults(
                        new RunPropertiesDefault(new RunPropertiesBaseStyle(
                            new RunFonts { Ascii = Fonte, HighAnsi = Fonte, ComplexScript = Fonte },
                            new FontSize { Val = "22" })),
                        new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(
                            new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto }))));

                    var body = new Body();
                    foreach (var bloco in blocos) body.Append(bloco);
                    // O Word exige um parágrafo depois de uma tabela no fim do corpo
                    if (!(body.LastChild is Paragraph)) body.Append(new Paragraph());
                    body.Append(new SectionProperties(
                        new PageSize { Width = (UInt32Value)(uint)LarguraPagina, Height = (UInt32Value)(uint)AlturaPagina },
                        new PageMargin { Top = Margem, Bottom = Margem, Left = (UInt32Value)(uint)Margem, Right = (UInt32Value)(uint)Margem, Header = 708U, Footer = 708U, Gutter = 0U }));

                    principal.Document = new Document(body);
                }

                return memoria.ToArray();
            }
        }

        // O HTML do modelo pronto para o ConversorHtmlDocx: tags em {{NOME}}, CSS no style de cada
        // elemento e quebras de página nas seções.
        public static string PrepararHtml(string html, TagsDoContrato tags)
        {
            var documento = new HtmlDocument();
            documento.LoadHtml(TrocarTags(html ?? string.Empty, tags));

            AplicarCss(documento);
            MarcarQuebrasDePagina(documento);
            return documento.DocumentNode.OuterHtml;
        }

        // Só vira {{NOME}} o que é tag da empresa: "<title></title>" e "<td></td>" têm o mesmo formato
        private static string TrocarTags(string html, TagsDoContrato tags)
        {
            var nomes = tags.Padrao.Concat(tags.Especificas)
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Key, StringComparer.OrdinalIgnoreCase);

            MatchEvaluator trocar = encontrada =>
            {
                string nome;
                return nomes.TryGetValue(encontrada.Groups[1].Value, out nome) ? "{{" + nome + "}}" : encontrada.Value;
            };

            return TagEscapada.Replace(TagAntiga.Replace(html, trocar), trocar);
        }

        // Copia as regras do <style> para o atributo style dos elementos que elas atingem. A ordem segue
        // a cascata: seletor menos específico primeiro e o style que o elemento já tinha por último, porque
        // o ConversorHtmlDocx fica com a última declaração de cada propriedade. "!important" é ignorado.
        private static void AplicarCss(HtmlDocument documento)
        {
            string css = ComentarioCss.Replace(string.Concat(documento.DocumentNode.Descendants("style").Select(s => s.InnerText)), string.Empty);
            var regrasPorElemento = new Dictionary<HtmlNode, List<Tuple<int, int, string>>>();
            int ordem = 0;

            foreach (Match regra in RegraCss.Matches(css))
            {
                string declaracoes = regra.Groups[2].Value.Replace("!important", string.Empty).Trim();

                foreach (string seletor in regra.Groups[1].Value.Split(','))
                {
                    var partes = seletor.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => ParteDoSeletor.Match(p))
                        .ToList();
                    if (partes.Count == 0 || partes.Any(p => !p.Success)) continue;

                    // Especificidade: 10 por classe, 1 por tag
                    int especificidade = partes.Sum(p => 10 * p.Groups[3].Captures.Count + (p.Groups[1].Success ? 1 : 0));
                    ordem++;

                    foreach (var elemento in documento.DocumentNode.Descendants().Where(n => n.NodeType == HtmlNodeType.Element && Atinge(n, partes, partes.Count - 1)))
                    {
                        List<Tuple<int, int, string>> regras;
                        if (!regrasPorElemento.TryGetValue(elemento, out regras)) regrasPorElemento[elemento] = regras = new List<Tuple<int, int, string>>();
                        regras.Add(Tuple.Create(especificidade, ordem, declaracoes));
                    }
                }
            }

            foreach (var item in regrasPorElemento)
            {
                var estilos = item.Value.OrderBy(r => r.Item1).ThenBy(r => r.Item2).Select(r => r.Item3).ToList();
                estilos.Add(item.Key.GetAttributeValue("style", string.Empty));
                item.Key.SetAttributeValue("style", string.Join(";", estilos.Where(e => e.Length > 0)));
            }
        }

        // A última parte do seletor atinge o elemento, e as anteriores atingem algum ancestral, na ordem
        private static bool Atinge(HtmlNode elemento, List<Match> partes, int indice)
        {
            if (!AtingeParte(elemento, partes[indice])) return false;
            if (indice == 0) return true;

            for (var pai = elemento.ParentNode; pai != null && pai.NodeType == HtmlNodeType.Element; pai = pai.ParentNode)
                if (Atinge(pai, partes, indice - 1)) return true;
            return false;
        }

        private static bool AtingeParte(HtmlNode elemento, Match parte)
        {
            if (parte.Groups[1].Success && !elemento.Name.Equals(parte.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) return false;

            var classes = elemento.GetAttributeValue("class", string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return parte.Groups[3].Captures.Cast<Capture>().All(c => classes.Contains(c.Value.Substring(1), StringComparer.OrdinalIgnoreCase));
        }

        // O gerador antigo começava página nova em cada filho do <body> com a classe "secao" e no que
        // vinha depois dele. A primeira seção do documento não ganha quebra.
        private static void MarcarQuebrasDePagina(HtmlDocument documento)
        {
            var corpo = documento.DocumentNode.SelectSingleNode("//body");
            if (corpo == null) return;

            var elementos = corpo.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element).ToList();
            for (int i = 1; i < elementos.Count; i++)
            {
                if (!EhSecao(elementos[i]) && !EhSecao(elementos[i - 1])) continue;

                string estilo = elementos[i].GetAttributeValue("style", string.Empty);
                elementos[i].SetAttributeValue("style", (estilo.Length > 0 ? estilo + ";" : string.Empty) + "page-break-before:always");
            }
        }

        // Mesmo teste do gerador antigo (Contains, não a classe exata)
        private static bool EhSecao(HtmlNode elemento)
        {
            return elemento.GetAttributeValue("class", string.Empty).Contains("secao");
        }
    }
}
