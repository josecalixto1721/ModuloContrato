using ModuloContrato.Docx;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace ModuloContrato.Docx.Tests
{
    // Preenchimento das tags {{NOME}} da minuta DOCX. Cada teste monta uma minuta mínima, preenche
    // e confere o texto e a estrutura do resultado, que também precisa passar no validador do OpenXML
    // (documento inválido o Word abre com erro ou nem abre).
    public class PreenchedorDocxTests
    {
        [Fact]
        public void Tag_dividida_em_varios_trechos_e_preenchida_mantendo_o_texto_em_volta()
        {
            // O Word costuma quebrar o que a pessoa digita em vários runs
            var minuta = Minuta(new Paragraph(
                Trecho("Loteamento "),
                Trecho("{{NOME", negrito: true),
                Trecho("LOTEAMENTO}}"),
                Trecho(", lote 7.")));

            var resultado = Preencher(minuta, new Dictionary<string, string> { { "NOMELOTEAMENTO", "JARDIM DAS ÁGUAS" } });

            Assert.Equal("Loteamento JARDIM DAS ÁGUAS, lote 7.", TextoDoCorpo(resultado));
            // O valor herda a formatação do trecho onde a tag começava
            var runDoValor = Corpo(resultado).Descendants<Run>().Single(r => r.InnerText == "JARDIM DAS ÁGUAS");
            Assert.NotNull(runDoValor.RunProperties?.Bold);
        }

        [Fact]
        public void Nome_da_tag_nao_diferencia_maiusculas_e_aceita_espacos()
        {
            var minuta = Minuta(new Paragraph(Trecho("Data: {{ data_fim_contrato }} e {{forma de pagamento}}.")));

            var resultado = Preencher(minuta, new Dictionary<string, string>
            {
                { "data_fim_contrato", "31/12/2030" },
                { "FORMA DE PAGAMENTO", "À VISTA" }
            });

            Assert.Equal("Data: 31/12/2030 e À VISTA.", TextoDoCorpo(resultado));
        }

        [Fact]
        public void Tag_sem_valor_some_do_documento_como_no_modelo_html()
        {
            var minuta = Minuta(new Paragraph(Trecho("Antes{{TAG_QUE_NAO_EXISTE}}depois")));

            var resultado = Preencher(minuta, new Dictionary<string, string>());

            Assert.Equal("Antesdepois", TextoDoCorpo(resultado));
        }

        [Fact]
        public void Valor_com_negrito_e_quebra_de_linha_vira_formatacao_do_word()
        {
            var minuta = Minuta(new Paragraph(Trecho("Comprador: {{DADOS_COMPRADOR}}")));

            var resultado = Preencher(minuta, new Dictionary<string, string>
            {
                { "DADOS_COMPRADOR", "<b>JOÃO DA SILVA,</b> BRASILEIRO<br>CPF 000.000.000-00" }
            });

            var corpo = Corpo(resultado);
            Assert.Equal("Comprador: JOÃO DA SILVA, BRASILEIROCPF 000.000.000-00", TextoDoCorpo(resultado));
            Assert.NotNull(corpo.Descendants<Run>().Single(r => r.InnerText == "JOÃO DA SILVA,").RunProperties?.Bold);
            Assert.Single(corpo.Descendants<Break>());
            Assert.Single(corpo.Elements<Paragraph>());
        }

        [Fact]
        public void Valor_com_tabela_divide_o_paragrafo_e_insere_a_tabela_no_lugar_da_tag()
        {
            var minuta = Minuta(new Paragraph(Trecho("Parcelas: {{TABELA_PARCELAS}} Fim.")));

            var resultado = Preencher(minuta, new Dictionary<string, string>
            {
                { "TABELA_PARCELAS", "<table><tr><th>Nº</th><th>Valor</th></tr><tr><td>1</td><td>R$ 100,00</td></tr></table>" }
            });

            var blocos = Corpo(resultado).ChildElements.Where(e => e is Paragraph || e is Table).ToList();
            Assert.Equal(3, blocos.Count);
            Assert.Equal("Parcelas:", blocos[0].InnerText.Trim());
            var tabela = Assert.IsType<Table>(blocos[1]);
            Assert.Equal(" Fim.", blocos[2].InnerText);

            var linhas = tabela.Elements<TableRow>().ToList();
            Assert.Equal(2, linhas.Count);
            Assert.Equal(new[] { "Nº", "Valor" }, linhas[0].Elements<TableCell>().Select(c => c.InnerText));
            Assert.Equal(new[] { "1", "R$ 100,00" }, linhas[1].Elements<TableCell>().Select(c => c.InnerText));
            // Cabeçalho (th) em negrito
            Assert.All(linhas[0].Descendants<Run>(), r => Assert.NotNull(r.RunProperties?.Bold));
        }

        [Fact]
        public void Tabela_de_assinatura_respeita_a_borda_desligada_por_celula()
        {
            // Mesmo HTML do gerarAssinaturaPadrao: só a linha de baixo da célula do meio fica visível
            var minuta = Minuta(new Paragraph(Trecho("{{ASSINATURAS}}")));
            const string html = "<table><tr>" +
                "<td style='width:50px; border: none;'></td>" +
                "<td style='width: 200px;height:40px; border-top: none; border-right: none;border-left: none;'></td>" +
                "<td style='width:50px; border: none;'></td></tr></table>";

            var resultado = Preencher(minuta, new Dictionary<string, string> { { "ASSINATURAS", html } });

            var celulas = Corpo(resultado).Descendants<TableCell>().ToList();
            Assert.Equal(3, celulas.Count);

            var meio = celulas[1].TableCellProperties.TableCellBorders;
            Assert.Equal(BorderValues.Nil, meio.GetFirstChild<TopBorder>().Val.Value);
            Assert.Equal(BorderValues.Nil, meio.GetFirstChild<LeftBorder>().Val.Value);
            Assert.Equal(BorderValues.Nil, meio.GetFirstChild<RightBorder>().Val.Value);
            Assert.Null(meio.GetFirstChild<BottomBorder>());
            // Colunas na proporção 50 | 200 | 50
            var grade = Corpo(resultado).Descendants<GridColumn>().Select(g => int.Parse(g.Width.Value)).ToList();
            Assert.Equal(4, grade[1] / grade[0]);
        }

        [Fact]
        public void Tabela_sozinha_em_celula_deixa_a_celula_terminando_em_paragrafo()
        {
            var celula = new TableCell(new Paragraph(Trecho("{{TABELA}}")));
            var minuta = Minuta(new Table(new TableProperties(), new TableGrid(new GridColumn { Width = "5000" }), new TableRow(celula)));

            var resultado = Preencher(minuta, new Dictionary<string, string> { { "TABELA", "<table><tr><td>dentro</td></tr></table>" } });

            var celulaExterna = Corpo(resultado).Elements<Table>().Single().Descendants<TableCell>().First();
            Assert.IsType<Table>(celulaExterna.Elements().First(e => !(e is TableCellProperties)));
            Assert.IsType<Paragraph>(celulaExterna.LastChild);
        }

        [Fact]
        public void Tags_do_cabecalho_e_do_rodape_tambem_sao_preenchidas()
        {
            var minuta = Minuta(new Paragraph(Trecho("Corpo")),
                cabecalho: new Paragraph(Trecho("Contrato nº {{CODIGOCONTRATO}}")),
                rodape: new Paragraph(Trecho("{{NOMELOTEAMENTO}}")));

            var resultado = Preencher(minuta, new Dictionary<string, string>
            {
                { "CODIGOCONTRATO", "1234" },
                { "NOMELOTEAMENTO", "RESIDENCIAL ALTO DO CRUZEIRO" }
            });

            using (var documento = Abrir(resultado))
            {
                Assert.Equal("Contrato nº 1234", documento.MainDocumentPart.HeaderParts.Single().Header.InnerText);
                Assert.Equal("RESIDENCIAL ALTO DO CRUZEIRO", documento.MainDocumentPart.FooterParts.Single().Footer.InnerText);
            }
        }

        [Fact]
        public void Tag_antiga_dentro_do_valor_e_resolvida_pelo_dicionario()
        {
            // Como o GerarTextoPagamento: o valor monta outras tags no formato <nome></nome>
            var minuta = Minuta(new Paragraph(Trecho("{{B3_TEXTO_ENTRADA}}")));

            var resultado = Preencher(minuta, new Dictionary<string, string>
            {
                { "B3_TEXTO_ENTRADA", "<b><B3_QUANTIDADE_ENTRADA></B3_QUANTIDADE_ENTRADA></b> PARCELA DE <td></td><b><B3_VALOR_ENTRADA></B3_VALOR_ENTRADA></b>" },
                { "B3_QUANTIDADE_ENTRADA", "01 (UMA)" },
                { "B3_VALOR_ENTRADA", "R$ 5.000,00" }
            });

            Assert.Equal("01 (UMA) PARCELA DE R$ 5.000,00", TextoDoCorpo(resultado));
        }

        [Fact]
        public void Valor_que_contem_chaves_duplas_nao_e_preenchido_de_novo()
        {
            var minuta = Minuta(new Paragraph(Trecho("{{TEXTO}}")));

            var resultado = Preencher(minuta, new Dictionary<string, string> { { "TEXTO", "use {{TEXTO}} no modelo" } });

            Assert.Equal("use {{TEXTO}} no modelo", TextoDoCorpo(resultado));
        }

        [Fact]
        public void Minuta_vazia_e_recusada()
        {
            Assert.Throws<ArgumentException>(() => PreenchedorDocx.Preencher(new byte[0], new Dictionary<string, string>()));
        }

        [Fact]
        public void Validacao_da_minuta_aceita_docx_e_recusa_outros_arquivos()
        {
            MinutaDocx.Validar(Minuta(new Paragraph(Trecho("ok"))));

            var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7 qualquer coisa");
            var zipQueNaoEhWord = new byte[] { (byte)'P', (byte)'K', 3, 4, 0, 0, 0, 0 };

            Assert.Equal("O arquivo da minuta não é um DOCX válido.", Assert.Throws<InvalidOperationException>(() => MinutaDocx.Validar(pdf)).Message);
            Assert.Throws<InvalidOperationException>(() => MinutaDocx.Validar(zipQueNaoEhWord));
            Assert.Throws<InvalidOperationException>(() => MinutaDocx.Validar(null));
        }

        #region Apoio

        internal static Run Trecho(string texto, bool negrito = false)
        {
            var run = new Run();
            if (negrito) run.Append(new RunProperties(new Bold()));
            run.Append(new Text(texto) { Space = SpaceProcessingModeValues.Preserve });
            return run;
        }

        internal static byte[] Minuta(OpenXmlElement conteudo, Paragraph cabecalho = null, Paragraph rodape = null)
        {
            using (var memoria = new MemoryStream())
            {
                using (var documento = WordprocessingDocument.Create(memoria, WordprocessingDocumentType.Document))
                {
                    var principal = documento.AddMainDocumentPart();
                    var secao = new SectionProperties(
                        new PageSize { Width = 11906, Height = 16838 },
                        new PageMargin { Top = 1134, Right = 1134, Bottom = 1134, Left = 1134, Header = 709, Footer = 709, Gutter = 0 });

                    if (cabecalho != null)
                    {
                        var parte = principal.AddNewPart<HeaderPart>();
                        parte.Header = new Header(cabecalho);
                        secao.InsertAt(new HeaderReference { Type = HeaderFooterValues.Default, Id = principal.GetIdOfPart(parte) }, 0);
                    }
                    if (rodape != null)
                    {
                        var parte = principal.AddNewPart<FooterPart>();
                        parte.Footer = new Footer(rodape);
                        secao.InsertAt(new FooterReference { Type = HeaderFooterValues.Default, Id = principal.GetIdOfPart(parte) }, cabecalho != null ? 1 : 0);
                    }

                    var corpo = new Body(conteudo);
                    // Corpo que termina em tabela precisa de um parágrafo antes da seção
                    if (conteudo is Table) corpo.Append(new Paragraph());
                    corpo.Append(secao);
                    principal.Document = new Document(corpo);
                }
                return memoria.ToArray();
            }
        }

        internal static byte[] Preencher(byte[] minuta, IDictionary<string, string> valores)
        {
            var resultado = PreenchedorDocx.Preencher(minuta, valores);
            AssertDocumentoValido(resultado);
            return resultado;
        }

        internal static void AssertDocumentoValido(byte[] docx)
        {
            using (var documento = Abrir(docx))
            {
                var erros = new OpenXmlValidator(FileFormatVersions.Office2010).Validate(documento)
                    .Select(e => e.Description + " em " + e.Path?.XPath)
                    .ToList();
                Assert.True(erros.Count == 0, "Documento inválido:\n" + string.Join("\n", erros));
            }
        }

        internal static WordprocessingDocument Abrir(byte[] docx)
        {
            return WordprocessingDocument.Open(new MemoryStream(docx), false);
        }

        internal static Body Corpo(byte[] docx)
        {
            using (var documento = Abrir(docx))
            {
                return (Body)documento.MainDocumentPart.Document.Body.CloneNode(true);
            }
        }

        internal static string TextoDoCorpo(byte[] docx)
        {
            return string.Concat(Corpo(docx).Descendants<Text>().Select(t => t.Text));
        }

        #endregion
    }
}
