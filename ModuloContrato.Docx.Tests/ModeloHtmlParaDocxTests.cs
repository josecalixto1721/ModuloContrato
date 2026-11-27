using ModuloContrato.Docx;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace ModuloContrato.Docx.Tests
{
    // Modelo antigo (HTML) convertido na minuta DOCX que abre no editor da tela Contrato › Edit
    // (ModuloContrato.Docx/ModeloHtmlParaDocx.cs).
    public class ModeloHtmlParaDocxTests
    {
        private static readonly TagsDoContrato Tags = new TagsDoContrato
        {
            Padrao = new List<string> { "LOTE", "QUADRA" },
            Especificas = new List<string> { "B3_VALOR_ENTRADA" },
        };

        [Fact]
        public void Tag_antiga_da_empresa_vira_chaves_duplas_com_o_nome_do_codigo()
        {
            string html = ModeloHtmlParaDocx.PrepararHtml("<p>Lote <LOTE></LOTE>, quadra <quadra> </quadra>, entrada <B3_VALOR_ENTRADA></B3_VALOR_ENTRADA></p>", Tags);

            Assert.Contains("<p>Lote {{LOTE}}, quadra {{QUADRA}}, entrada {{B3_VALOR_ENTRADA}}</p>", html);
        }

        [Fact]
        public void Html_vazio_de_verdade_e_tag_que_a_empresa_nao_tem_nao_viram_tag()
        {
            string html = ModeloHtmlParaDocx.PrepararHtml("<html><head><title></title></head><body><table><tr><td></td></tr></table><NAO_EXISTE></NAO_EXISTE></body></html>", Tags);

            Assert.DoesNotContain("{{", html);
        }

        [Fact]
        public void Tag_escapada_pelo_summernote_tambem_vira_chaves_duplas()
        {
            string html = ModeloHtmlParaDocx.PrepararHtml("<p>&lt;LOTE&gt; e &lt;QUADRA&gt;&lt;/QUADRA&gt; com &lt;b&gt; escrito</p>", Tags);

            Assert.Contains("<p>{{LOTE}} e {{QUADRA}} com &lt;b&gt; escrito</p>", html);
        }

        [Fact]
        public void Css_do_style_vai_para_o_elemento_na_ordem_da_cascata()
        {
            string html = ModeloHtmlParaDocx.PrepararHtml(
                "<html><head><style>/* comentário */ .b { font-weight: bold } td, th { border: 0.5px solid black } .tabela td { text-align: right !important } p:not(.x) { color: red }</style></head>" +
                "<body><p class=\"b\" style=\"color: #123456\">x</p><table class=\"tabela\"><tr><td>1</td></tr></table></body></html>", Tags);

            // O style que o elemento já tinha fica por último e vence; o seletor com ":" (color: red) é ignorado
            Assert.Contains("<p class=\"b\" style=\"font-weight: bold;color: #123456\">", html);
            // Tag (especificidade 1) antes de classe + tag (11)
            Assert.Contains("<td style=\"border: 0.5px solid black;text-align: right\">", html);
        }

        [Fact]
        public void Secao_comeca_em_pagina_nova_e_o_que_vem_depois_dela_tambem()
        {
            // Como o gerador antigo: a capa fica junta, cada secao tem página própria e o resto começa outra
            string html = ModeloHtmlParaDocx.PrepararHtml(
                "<html><body><p>capa 1</p><p>capa 2</p><div class=\"secao\">A</div><div class=\"secao com-meia-borda\">B</div><p>fim 1</p><p>fim 2</p></body></html>", Tags);

            Assert.Equal(3, Regex.Matches(html, "page-break-before:always").Count);
            Assert.Contains("<p>capa 2</p>", html);
            Assert.Contains("<div class=\"secao\" style=\"page-break-before:always\">A", html);
            Assert.Contains("<div class=\"secao com-meia-borda\" style=\"page-break-before:always\">B", html);
            Assert.Contains("<p style=\"page-break-before:always\">fim 1</p><p>fim 2</p>", html);
        }

        [Fact]
        public void Primeira_secao_do_documento_nao_cria_pagina_em_branco()
        {
            string html = ModeloHtmlParaDocx.PrepararHtml("<html><body><div class=\"secao\">A</div></body></html>", Tags);

            Assert.DoesNotContain("page-break-before", html);
        }

        [Fact]
        public void Modelo_vira_um_docx_valido_que_o_preenchimento_entende()
        {
            byte[] docx = ModeloHtmlParaDocx.Converter(
                "<html><head><style>.b { font-weight: bold }</style></head><body>" +
                "<p>Capa</p><div class=\"secao\"><p>Lote <span class=\"b\"><LOTE></LOTE></span></p></div>" +
                "<div class=\"secao\"><table><tr><td>Quadra</td><td><QUADRA></QUADRA></td></tr></table></div></body></html>", Tags);

            using (var documento = WordprocessingDocument.Open(new MemoryStream(docx), false))
            {
                Assert.Empty(new OpenXmlValidator().Validate(documento));

                var corpo = documento.MainDocumentPart.Document.Body;
                var paragrafoDaTag = corpo.Elements<Paragraph>().Single(p => p.InnerText.Contains("{{LOTE}}"));
                Assert.NotNull(paragrafoDaTag.ParagraphProperties.PageBreakBefore);
                Assert.NotNull(paragrafoDaTag.Descendants<Run>().Single(r => r.InnerText == "{{LOTE}}").RunProperties.Bold);

                // A seção que começa com tabela ganha um parágrafo vazio com a quebra antes dela
                var antesDaTabela = corpo.Elements<Table>().Single().PreviousSibling<Paragraph>();
                Assert.NotNull(antesDaTabela.ParagraphProperties.PageBreakBefore);
                Assert.Equal(string.Empty, antesDaTabela.InnerText);
            }

            byte[] preenchido = PreenchedorDocx.Preencher(docx, new Dictionary<string, string> { { "LOTE", "12" }, { "QUADRA", "7" } });
            using (var documento = WordprocessingDocument.Open(new MemoryStream(preenchido), false))
            {
                string texto = documento.MainDocumentPart.Document.Body.InnerText;
                Assert.Contains("Lote 12", texto);
                Assert.Contains("Quadra7", texto);
                Assert.DoesNotContain("{{", texto);
            }
        }
    }
}
