# Feature: Leitor de tags
Status: done (sem teste manual com o site rodando)

## Objetivo
A tabela "Tags disponíveis", ao lado do editor da minuta DOCX (Contrato › Create/Edit), lista as tags que o contrato da empresa preenche. Assim, quem monta a minuta não precisa de um desenvolvedor para descobrir o nome da tag.

## Como era antes
- Fluxo HTML: não havia lista de tags. O nome da tag vinha da leitura do Service.
- De 28/10 a 10/11/2026: um teste lia os `.cs` com regex e gravava `Docx/catalogo-tags.json`, embutido na DLL. Removido.
- De 11/11 até esta entrega, `TagsDisponiveis` devolvia uma lista vazia.

## O que muda
| Arquivo | Mudança | Por quê |
|---|---|---|
| `Contrato.SistemaVenda/Docx/LeitorDeTags.cs` | novo | Lê as tags do IL do abstract e do Service |
| `Contrato.SistemaVenda/Docx/TagsDoContrato.cs` | renomeado (era `CatalogoTags.cs`) | O catálogo deixou de existir |
| `Contrato.SistemaVenda/Contrato.SistemaVenda.csproj` | edit | Inclui os dois arquivos |
| `UI.WebMvc.SistemaVenda/Controllers/Venda/ContratoController.cs` | edit | `TagsDisponiveis` chama o leitor |
| `BLL.Server.SistemaVenda.Tests/ContratoDocx/LeitorDeTagsTests.cs` | novo | Testes |

## Fluxo
```
GET /Contrato/TagsDisponiveis   (scripts/contrato/minuta-docx.js › carregarTags)
→ ContratoController.TagsDisponiveis()                        ● entrada: empresa pelo subdomínio
  → LeitorDeTags.DaEmpresa(codigo)                            ● ContratoFactory escolhe o Service
    → LeitorDeTags.DoService(tipo)                            ● cache por Service (lê só no 1º acesso; os 33 juntos levam ~3 s no teste)
      → Leitura.Do(tipo) → LeitorDeIL.Ler()                   ● percorre o IL de cada método
        → LeitorDeIL.Chamar()                                 ● acha AdicionarCampo/AdicionarCampoPadrao
      → LeitorDeTags.Ler()                                    ● aplica R1–R4 e separa padrão/específicas
← JSON { Padrao: [...], Especificas: [...] }                  ● saída: minuta-docx.js › montarTags
```

A geração do contrato (`AbstractContratoService.GerarDocx`) **não** usa o leitor.

## Regras
- R1: O nome da tag é o 1º argumento de `AdicionarCampo`/`AdicionarCampoPadrao`, quando é um texto fixo. Textos do valor (`"R$ "`) não contam.
- R2: `tag + "SUFIXO"` dentro de um método, chamado com `Metodo("PREFIXO", ...)`, vira `PREFIXOSUFIXO`. Vale para métodos do Service e do abstract.
- R3: Service que **não** sobrescreve `ObterValoresDasTags` = tags do abstract + o que ele grava pelo `AdicionarCampo` do abstract. A cópia privada de `AdicionarCampoPadrao` no Service (ex.: Infinity) não conta, porque grava num dicionário que ninguém lê.
- R4: Service que sobrescreve `ObterValoresDasTags` (Buriti, Gbn, GrupoNB, JJunior, JVirgilho, Petro, Provenda, RioParticipacoes, Royal) = só o que ele grava pelos próprios `AdicionarCampo`/`AdicionarCampoPadrao`.
- R5: C1..C44 (campos personalizados) entram por regra no abstract, e no Service de R4 só se ele copiar `campo.Key` para o próprio dicionário.
- R6: "Padrão" = existe no abstract; "Específica" = o resto.
- R7: Empresa sem Service próprio usa o Service padrão da factory (`ContratoBuritiService`).

## Decisões
- **Ler o IL, não o `.cs`.** O IIS só recebe a DLL. As alternativas descartadas foram embutir os `.cs` na DLL (decisão do usuário), gerar a lista no build (mexe no pipeline) e rodar o Service com uma venda falsa (10 Services acessam banco ou UAU, e as tags condicionais não apareceriam).
- **A pilha do IL é simulada** (`LeitorDeIL`), porque o último texto antes da chamada pode ser parte do valor. Em `?:` com dois nomes diferentes, a tag é ignorada.
- **Erros de leitura geram exceção** (`InvalidOperationException` com o nome do método), em vez de ser engolidos. O teste `Todos_os_Services_sao_lidos_e_tem_tags_padrao` pega o erro antes da produção. Na tela, o painel mostra "Não foi possível carregar as tags".
- **Limite:** um nome de tag que sai de uma variável, como `string t = "X"; AdicionarCampo(t, ...)`, não aparece. O catálogo antigo tinha o mesmo limite.

## Validação feita (2026-11-18)
O leitor foi comparado com o `catalogo-tags.json` do commit `3f2d64e3a`, em Debug e em Release: 33 de 33 Services idênticos (mesmas tags, mesmo grupo).

## Como rodar os testes
```
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" BLL.Server.SistemaVenda.Tests\BLL.Server.SistemaVenda.Tests.csproj /restore /p:Configuration=Debug
vstest.console.exe BLL.Server.SistemaVenda.Tests\bin\Debug\net472\BLL.Server.SistemaVenda.Tests.dll /TestCaseFilter:"FullyQualifiedName~LeitorDeTags"
```
Deploy: nenhum passo novo, porque o leitor vai dentro do `Contrato.SistemaVenda.dll`.
