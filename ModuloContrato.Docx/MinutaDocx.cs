using DocumentFormat.OpenXml.Packaging;
using System;
using System.IO;

namespace ModuloContrato.Docx
{
    // Regras do arquivo da minuta DOCX que não dependem de onde ele é guardado. Quem guarda
    // (Blob, banco) é o sistema que usa a biblioteca.
    public static class MinutaDocx
    {
        public const string TipoConteudo = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

        // Confere se o arquivo é mesmo um documento do Word antes de virar minuta. Lança
        // InvalidOperationException com a mensagem para o usuário.
        public static void Validar(byte[] conteudo)
        {
            // Todo DOCX é um ZIP, e todo ZIP começa com "PK"
            if (conteudo == null || conteudo.Length < 2 || conteudo[0] != 'P' || conteudo[1] != 'K')
                throw new InvalidOperationException("O arquivo da minuta não é um DOCX válido.");

            try
            {
                using (var memoria = new MemoryStream(conteudo, false))
                using (var documento = WordprocessingDocument.Open(memoria, false))
                {
                    if (documento.MainDocumentPart?.Document?.Body == null)
                        throw new InvalidOperationException("O arquivo da minuta não tem o corpo de um documento do Word.");
                }
            }
            catch (OpenXmlPackageException)
            {
                throw new InvalidOperationException("O arquivo da minuta não é um DOCX válido.");
            }
            catch (FileFormatException)
            {
                throw new InvalidOperationException("O arquivo da minuta não é um DOCX válido.");
            }
            catch (InvalidDataException)
            {
                throw new InvalidOperationException("O arquivo da minuta não é um DOCX válido.");
            }
        }
    }
}
