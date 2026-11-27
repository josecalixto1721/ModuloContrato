using ModuloContrato.Docx;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace ModuloContrato.Docx.Tests
{
    // Leitor de tags com uma classe base de mentira, no mesmo formato do AbstractContratoService do
    // SistemaVenda. Os testes com os Services reais das empresas ficam no SistemaVenda.
    public class LeitorDeTagsTests
    {
        private abstract class ContratoBase
        {
            private readonly Dictionary<string, string> campos = new Dictionary<string, string>();

            protected string Lote = "";
            protected string Quadra = "";

            protected ContratoBase()
            {
                AdicionarCampoPadrao("NOMELOTEAMENTO", "", campos);
            }

            private void AdicionarCampoPadrao(string key, string value, IDictionary<string, string> _campos)
            {
                _campos[key] = value;
            }

            protected void AdicionarCampo(string key, string value)
            {
                campos[key] = value;
            }

            protected void PreencherPagamento(string tag)
            {
                AdicionarCampo(tag + "VALOR_ENTRADA", "");
            }

            protected virtual IDictionary<string, string> ObterValoresDasTags()
            {
                return campos;
            }
        }

        private class ServiceComTextoNoValor : ContratoBase
        {
            public ServiceComTextoNoValor()
            {
                AdicionarCampo("TAG_FIXA", "R$ " + Lote + " / " + Quadra);
            }
        }

        private class ServiceComPrefixo : ContratoBase
        {
            public ServiceComPrefixo()
            {
                PreencherPagamento("B3_");
            }
        }

        private class ServiceComDicionarioProprio : ContratoBase
        {
            private readonly Dictionary<string, string> proprio = new Dictionary<string, string>();

            protected override IDictionary<string, string> ObterValoresDasTags()
            {
                proprio["SO_DO_SERVICE"] = "";
                return proprio;
            }
        }

        private static readonly LeitorDeTags Leitor = new LeitorDeTags(typeof(ContratoBase));

        [Fact]
        public void Service_que_usa_o_dicionario_da_base_tem_as_tags_padrao_e_as_proprias()
        {
            var tags = Leitor.DoService(typeof(ServiceComTextoNoValor));

            Assert.Contains("NOMELOTEAMENTO", tags.Padrao);
            Assert.Contains("C1", tags.Padrao);
            Assert.Contains("TAG_FIXA", tags.Especificas);
        }

        [Fact]
        public void O_nome_da_tag_e_o_primeiro_argumento_mesmo_com_textos_no_valor()
        {
            var tags = Leitor.DoService(typeof(ServiceComTextoNoValor));

            Assert.DoesNotContain("R$ ", tags.Especificas);
            Assert.DoesNotContain(" / ", tags.Especificas);
        }

        [Fact]
        public void Tags_montadas_com_prefixo_entram()
        {
            var tags = Leitor.DoService(typeof(ServiceComPrefixo));

            Assert.Contains("B3_VALOR_ENTRADA", tags.Padrao.Concat(tags.Especificas));
        }

        [Fact]
        public void Service_com_dicionario_proprio_nao_herda_as_tags_da_base()
        {
            var tags = Leitor.DoService(typeof(ServiceComDicionarioProprio));

            Assert.DoesNotContain("NOMELOTEAMENTO", tags.Padrao);
            Assert.DoesNotContain("C1", tags.Padrao);
        }
    }
}
