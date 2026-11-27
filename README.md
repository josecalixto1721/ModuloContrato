# ModuloContrato

Tudo o que é da minuta DOCX do contrato, separado do SistemaVenda: o editor que abre na tela e a biblioteca C# que preenche a minuta.

```
ModuloContrato/
├── ModuloContrato.Docx/        biblioteca C# (.NET Framework 4.6.1)
├── ModuloContrato.Docx.Tests/  testes xUnit
├── editor/                     editor de minutas (TypeScript + React), ver editor/README.md
└── docs/                       documentação das funcionalidades
```

## Biblioteca C# (`ModuloContrato.Docx`)

Não sabe de onde vêm os dados da venda nem onde a minuta é guardada. Recebe a minuta e os valores, e devolve o contrato pronto.

| Classe | O que faz |
|---|---|
| `PreenchedorDocx` | Troca cada `{{TAG}}` da minuta pelo valor e devolve o DOCX preenchido. |
| `ConversorHtmlDocx` | Transforma valores de tag em HTML (tabela de parcelas, negrito) em tabela e texto do Word. |
| `ModeloHtmlParaDocx` | Converte o contrato HTML antigo de uma empresa em DOCX, para abrir no editor. |
| `LeitorDeTags` | Descobre quais tags cada Service de empresa preenche, lendo o código compilado. Recebe a classe base dos contratos no construtor: `new LeitorDeTags(typeof(AbstractContratoService))`. |
| `TagsDoContrato` | As listas de tags (padrão e da empresa) para o painel ao lado do editor. |
| `MinutaDocx` | Tipo do arquivo DOCX e validação do arquivo enviado. |

```
dotnet test
```

## O que continua no SistemaVenda

Depende do banco, do Blob ou das telas, e por isso não veio:

- as telas (`Views/Contrato/Create`, `Edit`, `Visualizar`) e as actions do `ContratoController`;
- a tabela `ModeloContratoDocx`;
- buscar a última versão da minuta no banco e baixar o arquivo do Blob;
- as tags de cada empresa (`ObterValoresDasTags` dos Services) e o `GerarDocx` do `AbstractContratoService`;
- o `DaEmpresa(codigoEmpresa)` do leitor de tags, que usa a `ContratoFactory`;
- os testes que usam os Services reais das empresas.

A forma de o SistemaVenda usar este repositório (DLL, pacote, endereço do editor) ainda vai ser definida.
