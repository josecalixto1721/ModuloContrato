using System;
using System.Collections.Generic;

namespace ModuloContrato.Docx
{
    // Tags que o contrato de uma empresa preenche, separadas para a tabela da tela da minuta.
    public class TagsDoContrato
    {
        // Tags que vêm do AbstractContratoService (comuns a todas as empresas).
        public List<string> Padrao { get; set; } = new List<string>();

        // Tags que só o Service da empresa cria.
        public List<string> Especificas { get; set; } = new List<string>();

        // Padrão + específicas: nomes que uma tag dinâmica não pode usar.
        public HashSet<string> NomesDoCodigo()
        {
            var nomes = new HashSet<string>(Padrao, StringComparer.OrdinalIgnoreCase);
            nomes.UnionWith(Especificas);
            return nomes;
        }
    }
}
