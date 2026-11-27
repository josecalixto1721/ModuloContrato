using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlAgilityPack;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace ModuloContrato.Docx
{
    // Converte o HTML que os Services montam nos valores das tags (negrito, quebras de linha,
    // parágrafos e tabelas) em elementos do Word.
    //
    // Cobre o HTML que os valores realmente usam. Elemento desconhecido vira só o texto dele.
    // O texto gerado herda a formatação do trecho onde a tag estava (fonte, tamanho, cor),
    // e o HTML acrescenta por cima o que pedir (negrito, itálico...).
    internal class ConversorHtmlDocx
    {
        private static readonly Regex ElementoDeBloco = new Regex(
            @"<\s*(p|div|table|ul|ol|li|h[1-6]|blockquote|pre|hr|center)\b", RegexOptions.IgnoreCase);

        private static readonly Regex EspacosHtml = new Regex(@"[ \t\r\n\f]+");

        private static readonly Regex CaracteresDeControle = new Regex(@"[\x00-\x08\x0B\x0E-\x1F]");

        // 1px = 15 twips (1/20 de ponto); 1pt = 20 twips
        private const int TwipsPorPixel = 15;

        private readonly RunProperties formatacaoBase;
        private readonly ParagraphProperties paragrafoBase;
        private readonly int larguraUtil;

        // formatacaoBase: Formatação do trecho onde a tag estava. Pode ser nula.
        // paragrafoBase: Formatação do parágrafo onde a tag estava, já sem quebra de seção e sem numeração.
        // larguraUtil: Largura útil da página em twips, usada para dividir as colunas das tabelas.
        public ConversorHtmlDocx(RunProperties formatacaoBase, ParagraphProperties paragrafoBase, int larguraUtil)
        {
            this.formatacaoBase = formatacaoBase;
            this.paragrafoBase = paragrafoBase;
            this.larguraUtil = larguraUtil;
        }

        // Diz se o valor tem parágrafo ou tabela. Nesse caso ele não cabe dentro de um parágrafo do Word
        // e precisa de ConverterBlocos.
        public static bool TemBloco(string html)
        {
            return !string.IsNullOrEmpty(html) && ElementoDeBloco.IsMatch(html);
        }

        // Converte um valor sem parágrafos nem tabelas em runs, para entrar no lugar da tag dentro do parágrafo.
        public List<OpenXmlElement> ConverterTrecho(string html)
        {
            var linha = new Linha();
            Percorrer(CarregarHtml(html), new Formatacao(), new Contexto(linha, null, null));
            linha.AparaExtremidades();
            return linha.Elementos;
        }

        // Converte um valor com parágrafos ou tabelas em parágrafos e tabelas do Word.
        public List<OpenXmlElement> ConverterBlocos(string html)
        {
            var blocos = new List<OpenXmlElement>();
            var contexto = new Contexto(new Linha(), blocos, CriarParagrafo);
            Percorrer(CarregarHtml(html), new Formatacao(), contexto);
            contexto.FecharParagrafo();
            return blocos;
        }

        private static HtmlNode CarregarHtml(string html)
        {
            var documento = new HtmlDocument();
            documento.LoadHtml(html ?? string.Empty);
            return documento.DocumentNode;
        }

        #region Percurso do HTML

        private void Percorrer(HtmlNode no, Formatacao formatacao, Contexto contexto)
        {
            foreach (var filho in no.ChildNodes)
            {
                if (filho.NodeType == HtmlNodeType.Text)
                {
                    AdicionarTexto(((HtmlTextNode)filho).Text, formatacao, contexto);
                    continue;
                }

                if (filho.NodeType != HtmlNodeType.Element) continue;

                switch (filho.Name.ToLowerInvariant())
                {
                    case "script":
                    case "style":
                    case "head":
                    case "title":
                    case "img":
                        break;

                    case "br":
                        contexto.Linha.Adicionar(CriarRun(formatacao, new Break()), false);
                        break;

                    case "table":
                        contexto.FecharParagrafo();
                        if (QuebraDePagina(filho)) contexto.QuebraDePagina = true;
                        var tabela = ConverterTabela(filho, formatacao, contexto.Alinhamento);
                        if (tabela != null)
                        {
                            contexto.AdicionarQuebraPendente();
                            contexto.AdicionarBloco(tabela);
                        }
                        break;

                    case "hr":
                        contexto.FecharParagrafo();
                        contexto.AdicionarBloco(CriarLinhaHorizontal());
                        break;

                    case "ul":
                    case "ol":
                        var listaAnterior = contexto.Lista;
                        contexto.Lista = new Lista(filho.Name.Equals("ol", StringComparison.OrdinalIgnoreCase));
                        Percorrer(filho, Aplicar(formatacao, filho), contexto);
                        contexto.Lista = listaAnterior;
                        break;

                    case "p":
                    case "div":
                    case "li":
                    case "h1":
                    case "h2":
                    case "h3":
                    case "h4":
                    case "h5":
                    case "h6":
                    case "blockquote":
                    case "pre":
                    case "center":
                        contexto.FecharParagrafo();
                        if (QuebraDePagina(filho)) contexto.QuebraDePagina = true;
                        var alinhamentoAnterior = contexto.Alinhamento;
                        contexto.Alinhamento = Alinhamento(filho) ?? contexto.Alinhamento;

                        if (filho.Name.Equals("li", StringComparison.OrdinalIgnoreCase))
                            AdicionarTexto(contexto.Lista?.ProximoMarcador() ?? "• ", formatacao, contexto);

                        Percorrer(filho, Aplicar(formatacao, filho), contexto);
                        contexto.FecharParagrafo();
                        contexto.Alinhamento = alinhamentoAnterior;
                        break;

                    default:
                        Percorrer(filho, Aplicar(formatacao, filho), contexto);
                        break;
                }
            }
        }

        private void AdicionarTexto(string htmlTexto, Formatacao formatacao, Contexto contexto)
        {
            // Como no navegador: espaços, tabs e quebras de linha do código viram um espaço só
            string texto = EspacosHtml.Replace(WebUtility.HtmlDecode(htmlTexto), " ");
            // Caractere de controle não é permitido no XML do Word e impediria gravar o documento
            texto = CaracteresDeControle.Replace(texto, string.Empty);
            if (texto.Length == 0) return;

            if (texto[0] == ' ' && contexto.Linha.TerminaComEspaco) texto = texto.Substring(1);
            if (texto.Length == 0) return;

            var run = CriarRun(formatacao, new Text(texto) { Space = SpaceProcessingModeValues.Preserve });
            contexto.Linha.Adicionar(run, texto[texto.Length - 1] == ' ');
        }

        private Run CriarRun(Formatacao formatacao, OpenXmlElement conteudo)
        {
            var run = new Run();
            var propriedades = CriarFormatacao(formatacao);
            if (propriedades != null) run.Append(propriedades);
            run.Append(conteudo);
            return run;
        }

        #endregion

        #region Tabelas

        private Table ConverterTabela(HtmlNode noTabela, Formatacao formatacao, JustificationValues? alinhamentoHerdado)
        {
            var linhas = LinhasDaTabela(noTabela);
            if (linhas.Count == 0) return null;

            int colunas = Math.Max(1, linhas.Max(tr => CelulasDaLinha(tr).Sum(Colspan)));
            var estilo = Estilo(noTabela);

            int percentual = LerPercentual(Valor(estilo, "width")) ?? LerPercentual(noTabela.GetAttributeValue("width", null)) ?? 100;
            percentual = Math.Max(1, Math.Min(100, percentual));
            int[] larguras = LargurasDasColunas(linhas[0], colunas, larguraUtil * percentual / 100);

            var propriedades = new TableProperties();
            propriedades.TableWidth = new TableWidth { Width = (percentual * 50).ToString(CultureInfo.InvariantCulture), Type = TableWidthUnitValues.Pct };
            if (TemBorda(noTabela, estilo)) propriedades.TableBorders = CriarBordas();
            if (Valor(estilo, "margin").Contains("auto")) propriedades.TableJustification = new TableJustification { Val = TableRowAlignmentValues.Center };
            propriedades.TableCellMarginDefault = new TableCellMarginDefault(
                new TableCellLeftMargin { Width = 70, Type = TableWidthValues.Dxa },
                new TableCellRightMargin { Width = 70, Type = TableWidthValues.Dxa });

            var grade = new TableGrid();
            foreach (int largura in larguras) grade.Append(new GridColumn { Width = largura.ToString(CultureInfo.InvariantCulture) });

            var tabela = new Table(propriedades, grade);
            var alinhamentoTabela = Alinhamento(noTabela) ?? alinhamentoHerdado;
            var formatacaoTabela = Aplicar(formatacao, noTabela);

            foreach (var tr in linhas)
            {
                var linha = new TableRow();
                int? altura = LerPixels(Valor(Estilo(tr), "height")) ?? LerPixels(tr.GetAttributeValue("height", null));
                if (altura.HasValue)
                    linha.Append(new TableRowProperties(new TableRowHeight { Val = (UInt32Value)(uint)(altura.Value * TwipsPorPixel), HeightType = HeightRuleValues.AtLeast }));

                var alinhamentoLinha = Alinhamento(tr) ?? alinhamentoTabela;
                var formatacaoLinha = Aplicar(formatacaoTabela, tr);
                int ocupadas = 0;

                foreach (var td in CelulasDaLinha(tr))
                {
                    int span = Math.Min(Colspan(td), colunas - ocupadas);
                    if (span <= 0) break;

                    var formatacaoCelula = Aplicar(formatacaoLinha, td);
                    var conteudo = ConverterCelula(td, formatacaoCelula, Alinhamento(td) ?? alinhamentoLinha);
                    linha.Append(CriarCelula(larguras.Skip(ocupadas).Take(span).Sum(), span, conteudo, BordasDaCelula(td)));
                    ocupadas += span;
                }

                // O Word espera que toda linha preencha a grade
                for (; ocupadas < colunas; ocupadas++) linha.Append(CriarCelula(larguras[ocupadas], 1, new List<OpenXmlElement>(), null));

                tabela.Append(linha);
            }

            return tabela;
        }

        private List<OpenXmlElement> ConverterCelula(HtmlNode td, Formatacao formatacao, JustificationValues? alinhamento)
        {
            var blocos = new List<OpenXmlElement>();
            var contexto = new Contexto(new Linha(), blocos, CriarParagrafoDeCelula) { Alinhamento = alinhamento };
            Percorrer(td, formatacao, contexto);
            contexto.FecharParagrafo();
            return blocos;
        }

        private TableCell CriarCelula(int largura, int span, List<OpenXmlElement> conteudo, TableCellBorders bordas)
        {
            var propriedades = new TableCellProperties();
            propriedades.TableCellWidth = new TableCellWidth { Width = largura.ToString(CultureInfo.InvariantCulture), Type = TableWidthUnitValues.Dxa };
            if (span > 1) propriedades.GridSpan = new GridSpan { Val = span };
            if (bordas != null) propriedades.TableCellBorders = bordas;

            var celula = new TableCell(propriedades);
            foreach (var elemento in conteudo) celula.Append(elemento);

            // Toda célula precisa terminar num parágrafo, mesmo vazia ou com tabela dentro
            if (!(celula.LastChild is Paragraph)) celula.Append(CriarParagrafoDeCelula(null));
            return celula;
        }

        private static List<HtmlNode> LinhasDaTabela(HtmlNode tabela)
        {
            var linhas = new List<HtmlNode>();
            foreach (var filho in tabela.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element))
            {
                string nome = filho.Name.ToLowerInvariant();
                if (nome == "tr") linhas.Add(filho);
                else if (nome == "thead" || nome == "tbody" || nome == "tfoot")
                    linhas.AddRange(filho.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element && n.Name.Equals("tr", StringComparison.OrdinalIgnoreCase)));
            }
            return linhas;
        }

        private static IEnumerable<HtmlNode> CelulasDaLinha(HtmlNode tr)
        {
            return tr.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element
                && (n.Name.Equals("td", StringComparison.OrdinalIgnoreCase) || n.Name.Equals("th", StringComparison.OrdinalIgnoreCase)));
        }

        private static int Colspan(HtmlNode celula)
        {
            int span;
            return int.TryParse(celula.GetAttributeValue("colspan", "1"), out span) && span > 1 ? span : 1;
        }

        // No HTML, a borda vinha do CSS de cada modelo, que não existe mais. Padrão: borda fina,
        // como a regra "td, th { border: 0.5px solid black }" dos modelos. Ficam sem borda as tabelas de
        // assinatura e as que pedem explicitamente border="0" ou "border: none".
        private static bool TemBorda(HtmlNode tabela, Dictionary<string, string> estilo)
        {
            if (tabela.GetAttributeValue("class", string.Empty).IndexOf("assinatura", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (tabela.GetAttributeValue("border", null) == "0") return false;

            string borda = Valor(estilo, "border");
            return !(borda.StartsWith("none") || borda.StartsWith("0"));
        }

        // Largura de cada coluna, em twips. Se todas as células da primeira linha informam a largura
        // (px ou %), as colunas seguem a mesma proporção; senão, são iguais.
        private static int[] LargurasDasColunas(HtmlNode primeiraLinha, int colunas, int larguraTabela)
        {
            var iguais = Enumerable.Repeat(larguraTabela / colunas, colunas).ToArray();

            var celulas = CelulasDaLinha(primeiraLinha).ToList();
            if (celulas.Count != colunas || celulas.Any(c => Colspan(c) > 1)) return iguais;

            var pesos = new List<double>();
            int emPercentual = 0;
            foreach (var celula in celulas)
            {
                string largura = Valor(Estilo(celula), "width");
                if (largura.Length == 0) largura = celula.GetAttributeValue("width", string.Empty);

                int? pct = LerPercentual(largura);
                int? px = LerPixels(largura);
                if (pct.HasValue) { pesos.Add(pct.Value); emPercentual++; }
                else if (px.HasValue) pesos.Add(px.Value);
                else return iguais;
            }

            // Misturar % com px não dá proporção confiável
            if (emPercentual > 0 && emPercentual < pesos.Count) return iguais;

            double total = pesos.Sum();
            if (total <= 0) return iguais;
            if (emPercentual > 0) total = Math.Max(total, 100);

            return pesos.Select(p => (int)(larguraTabela * p / total)).ToArray();
        }

        // Bordas que a célula liga ou desliga no estilo (border, border-top...). As linhas de
        // assinatura dependem disso: a célula desliga três lados e deixa só a linha de baixo.
        private static TableCellBorders BordasDaCelula(HtmlNode celula)
        {
            var estilo = Estilo(celula);
            BorderValues? geral = LerBorda(Valor(estilo, "border"));
            BorderValues? topo = LerBorda(Valor(estilo, "border-top")) ?? geral;
            BorderValues? esquerda = LerBorda(Valor(estilo, "border-left")) ?? geral;
            BorderValues? baixo = LerBorda(Valor(estilo, "border-bottom")) ?? geral;
            BorderValues? direita = LerBorda(Valor(estilo, "border-right")) ?? geral;
            if (!topo.HasValue && !esquerda.HasValue && !baixo.HasValue && !direita.HasValue) return null;

            var bordas = new TableCellBorders();
            if (topo.HasValue) bordas.Append(new TopBorder { Val = topo.Value, Size = 4, Color = "000000" });
            if (esquerda.HasValue) bordas.Append(new LeftBorder { Val = esquerda.Value, Size = 4, Color = "000000" });
            if (baixo.HasValue) bordas.Append(new BottomBorder { Val = baixo.Value, Size = 4, Color = "000000" });
            if (direita.HasValue) bordas.Append(new RightBorder { Val = direita.Value, Size = 4, Color = "000000" });
            return bordas;
        }

        private static BorderValues? LerBorda(string valor)
        {
            if (string.IsNullOrEmpty(valor)) return null;
            if (valor.StartsWith("none") || valor.StartsWith("hidden") || Regex.IsMatch(valor, @"^0(\.0+)?\s*(px|pt)?(\s|$)")) return BorderValues.Nil;
            if (Regex.IsMatch(valor, @"solid|dotted|dashed|double|^\d")) return BorderValues.Single;
            return null;
        }

        private static TableBorders CriarBordas()
        {
            // Tamanho em oitavos de ponto: 4 = 0,5pt
            return new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "000000" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "000000" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "000000" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Color = "000000" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "000000" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "000000" });
        }

        #endregion

        #region Parágrafos e formatação

        private Paragraph CriarParagrafo(JustificationValues? alinhamento)
        {
            var propriedades = paragrafoBase != null
                ? (ParagraphProperties)paragrafoBase.CloneNode(true)
                : new ParagraphProperties();

            if (alinhamento.HasValue) propriedades.Justification = new Justification { Val = alinhamento.Value };
            return new Paragraph(propriedades);
        }

        private static Paragraph CriarParagrafoDeCelula(JustificationValues? alinhamento)
        {
            // Dentro da tabela não vale o recuo nem o espaçamento do parágrafo da minuta
            var propriedades = new ParagraphProperties();
            propriedades.SpacingBetweenLines = new SpacingBetweenLines { Before = "0", After = "0" };
            if (alinhamento.HasValue) propriedades.Justification = new Justification { Val = alinhamento.Value };
            return new Paragraph(propriedades);
        }

        private Paragraph CriarLinhaHorizontal()
        {
            var paragrafo = CriarParagrafo(null);
            paragrafo.ParagraphProperties.ParagraphBorders = new ParagraphBorders(
                new BottomBorder { Val = BorderValues.Single, Size = 6, Color = "000000" });
            return paragrafo;
        }

        private RunProperties CriarFormatacao(Formatacao formatacao)
        {
            var propriedades = formatacaoBase != null
                ? (RunProperties)formatacaoBase.CloneNode(true)
                : new RunProperties();

            if (formatacao.Negrito.HasValue)
                propriedades.Bold = formatacao.Negrito.Value ? new Bold() : new Bold { Val = false };
            if (formatacao.Italico.HasValue)
                propriedades.Italic = formatacao.Italico.Value ? new Italic() : new Italic { Val = false };
            if (formatacao.Sublinhado.HasValue)
                propriedades.Underline = new Underline { Val = formatacao.Sublinhado.Value ? UnderlineValues.Single : UnderlineValues.None };
            if (formatacao.Cor != null)
                propriedades.Color = new Color { Val = formatacao.Cor };
            if (formatacao.TamanhoMeioPontos.HasValue)
            {
                string tamanho = formatacao.TamanhoMeioPontos.Value.ToString(CultureInfo.InvariantCulture);
                propriedades.FontSize = new FontSize { Val = tamanho };
                propriedades.FontSizeComplexScript = new FontSizeComplexScript { Val = tamanho };
            }
            if (formatacao.Posicao.HasValue)
                propriedades.VerticalTextAlignment = new VerticalTextAlignment { Val = formatacao.Posicao.Value };

            return propriedades.HasChildren ? propriedades : null;
        }

        private static Formatacao Aplicar(Formatacao atual, HtmlNode elemento)
        {
            var nova = atual;
            switch (elemento.Name.ToLowerInvariant())
            {
                case "b":
                case "strong":
                case "th":
                case "h1":
                case "h2":
                case "h3":
                case "h4":
                case "h5":
                case "h6":
                    nova.Negrito = true;
                    break;
                case "i":
                case "em":
                    nova.Italico = true;
                    break;
                case "u":
                case "ins":
                    nova.Sublinhado = true;
                    break;
                case "sup":
                    nova.Posicao = VerticalPositionValues.Superscript;
                    break;
                case "sub":
                    nova.Posicao = VerticalPositionValues.Subscript;
                    break;
                case "font":
                    nova.Cor = LerCor(elemento.GetAttributeValue("color", null)) ?? nova.Cor;
                    break;
            }

            var estilo = Estilo(elemento);
            string peso = Valor(estilo, "font-weight");
            if (peso == "bold" || peso == "bolder" || peso == "600" || peso == "700" || peso == "800" || peso == "900") nova.Negrito = true;
            else if (peso == "normal" || peso == "400") nova.Negrito = false;

            string fonte = Valor(estilo, "font-style");
            if (fonte == "italic") nova.Italico = true;
            else if (fonte == "normal") nova.Italico = false;

            string decoracao = Valor(estilo, "text-decoration");
            if (decoracao.Contains("underline")) nova.Sublinhado = true;
            else if (decoracao == "none") nova.Sublinhado = false;

            nova.Cor = LerCor(Valor(estilo, "color")) ?? nova.Cor;
            nova.TamanhoMeioPontos = LerTamanhoFonte(Valor(estilo, "font-size")) ?? nova.TamanhoMeioPontos;
            return nova;
        }

        private static bool QuebraDePagina(HtmlNode elemento)
        {
            return Valor(Estilo(elemento), "page-break-before") == "always";
        }

        private static JustificationValues? Alinhamento(HtmlNode elemento)
        {
            if (elemento.Name.Equals("center", StringComparison.OrdinalIgnoreCase)) return JustificationValues.Center;

            string valor = Valor(Estilo(elemento), "text-align");
            if (valor.Length == 0) valor = elemento.GetAttributeValue("align", string.Empty).Trim().ToLowerInvariant();

            switch (valor)
            {
                case "center": return JustificationValues.Center;
                case "right": return JustificationValues.Right;
                case "justify": return JustificationValues.Both;
                case "left": return JustificationValues.Left;
                default: return null;
            }
        }

        #endregion

        #region Leitura de CSS

        private static Dictionary<string, string> Estilo(HtmlNode elemento)
        {
            var estilo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var declaracao in elemento.GetAttributeValue("style", string.Empty).Split(';'))
            {
                int separador = declaracao.IndexOf(':');
                if (separador <= 0) continue;
                estilo[declaracao.Substring(0, separador).Trim()] = declaracao.Substring(separador + 1).Trim().ToLowerInvariant();
            }
            return estilo;
        }

        private static string Valor(Dictionary<string, string> estilo, string propriedade)
        {
            string valor;
            return estilo.TryGetValue(propriedade, out valor) ? valor : string.Empty;
        }

        private static int? LerPercentual(string valor)
        {
            var m = Regex.Match(valor ?? string.Empty, @"^\s*(\d+(?:\.\d+)?)\s*%");
            return m.Success ? (int?)(int)double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        }

        private static int? LerPixels(string valor)
        {
            var m = Regex.Match(valor ?? string.Empty, @"^\s*(\d+(?:\.\d+)?)\s*(px)?\s*$", RegexOptions.IgnoreCase);
            return m.Success ? (int?)(int)double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        }

        private static int? LerTamanhoFonte(string valor)
        {
            var m = Regex.Match(valor ?? string.Empty, @"^\s*(\d+(?:\.\d+)?)\s*(pt|px)\s*$");
            if (!m.Success) return null;

            double tamanho = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double pontos = m.Groups[2].Value == "px" ? tamanho * 0.75 : tamanho;
            return (int)Math.Round(pontos * 2);
        }

        private static string LerCor(string valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            valor = valor.Trim().ToLowerInvariant();

            var hex = Regex.Match(valor, @"^#([0-9a-f]{6}|[0-9a-f]{3})$");
            if (hex.Success)
            {
                string cor = hex.Groups[1].Value;
                if (cor.Length == 3) cor = string.Concat(cor.Select(c => new string(c, 2)));
                return cor.ToUpperInvariant();
            }

            var rgb = Regex.Match(valor, @"^rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)$");
            if (rgb.Success)
                return string.Concat(Enumerable.Range(1, 3).Select(i => Math.Min(255, int.Parse(rgb.Groups[i].Value)).ToString("X2")));

            switch (valor)
            {
                case "black": return "000000";
                case "white": return "FFFFFF";
                case "red": return "FF0000";
                case "blue": return "0000FF";
                case "green": return "008000";
                case "gray":
                case "grey": return "808080";
                default: return null;
            }
        }

        #endregion

        #region Estado do percurso

        private struct Formatacao
        {
            public bool? Negrito;
            public bool? Italico;
            public bool? Sublinhado;
            public string Cor;
            public int? TamanhoMeioPontos;
            public VerticalPositionValues? Posicao;
        }

        // Runs acumulados que vão formar o próximo parágrafo (ou o trecho, quando não há bloco).
        private class Linha
        {
            public List<OpenXmlElement> Elementos { get; private set; } = new List<OpenXmlElement>();
            public bool TerminaComEspaco { get; private set; } = true;

            public void Adicionar(Run run, bool terminaComEspaco)
            {
                Elementos.Add(run);
                TerminaComEspaco = terminaComEspaco || run.GetFirstChild<Break>() != null;
            }

            public void Limpar()
            {
                Elementos = new List<OpenXmlElement>();
                TerminaComEspaco = true;
            }

            // Tira os espaços do começo e do fim, como o navegador faz no começo e no fim da linha.
            public void AparaExtremidades()
            {
                var textos = Elementos.SelectMany(e => e.Descendants<Text>()).ToList();
                if (textos.Count == 0) return;

                textos[0].Text = textos[0].Text.TrimStart(' ');
                textos[textos.Count - 1].Text = textos[textos.Count - 1].Text.TrimEnd(' ');
                Elementos.RemoveAll(e => e.GetFirstChild<Text>() != null && e.Descendants<Text>().All(t => t.Text.Length == 0));
            }

            public bool TemConteudo
            {
                get { return Elementos.Any(e => e.GetFirstChild<Break>() != null || e.Descendants<Text>().Any(t => t.Text.Length > 0)); }
            }

            // Um <br> no fim de um bloco não cria linha nova no navegador; no Word criaria.
            public void RemoverQuebraFinal()
            {
                if (Elementos.Count > 0 && Elementos[Elementos.Count - 1].GetFirstChild<Break>() != null)
                    Elementos.RemoveAt(Elementos.Count - 1);
            }
        }

        private class Lista
        {
            private readonly bool numerada;
            private int contador;

            public Lista(bool numerada)
            {
                this.numerada = numerada;
            }

            public string ProximoMarcador()
            {
                contador++;
                return numerada ? contador + ". " : "• ";
            }
        }

        private class Contexto
        {
            private readonly List<OpenXmlElement> blocos;
            private readonly Func<JustificationValues?, Paragraph> criarParagrafo;

            public Contexto(Linha linha, List<OpenXmlElement> blocos, Func<JustificationValues?, Paragraph> criarParagrafo)
            {
                Linha = linha;
                this.blocos = blocos;
                this.criarParagrafo = criarParagrafo;
            }

            public Linha Linha { get; private set; }
            public JustificationValues? Alinhamento { get; set; }
            public Lista Lista { get; set; }

            // page-break-before: always num elemento: o próximo parágrafo criado começa em página nova
            public bool QuebraDePagina { get; set; }

            public void AdicionarBloco(OpenXmlElement bloco)
            {
                blocos?.Add(bloco);
            }

            // Tabela não tem como começar em página nova sozinha: entra um parágrafo vazio com a quebra antes dela
            public void AdicionarQuebraPendente()
            {
                if (!QuebraDePagina || blocos == null) return;

                var paragrafo = criarParagrafo(null);
                paragrafo.ParagraphProperties.PageBreakBefore = new PageBreakBefore();
                blocos.Add(paragrafo);
                QuebraDePagina = false;
            }

            // Transforma o que foi acumulado num parágrafo. No modo trecho (sem blocos) não faz nada.
            public void FecharParagrafo()
            {
                if (blocos == null) return;

                Linha.RemoverQuebraFinal();
                Linha.AparaExtremidades();
                if (Linha.TemConteudo)
                {
                    var paragrafo = criarParagrafo(Alinhamento);
                    if (QuebraDePagina)
                    {
                        paragrafo.ParagraphProperties.PageBreakBefore = new PageBreakBefore();
                        QuebraDePagina = false;
                    }
                    foreach (var elemento in Linha.Elementos) paragrafo.Append(elemento);
                    blocos.Add(paragrafo);
                }
                Linha.Limpar();
            }
        }

        #endregion
    }
}
