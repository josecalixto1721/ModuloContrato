# Feature: Modelo antigo (HTML) aberto como minuta DOCX
Status: done (sem teste manual com o site rodando)

## Objetivo
Não perder as minutas HTML que as empresas já têm. Na tela Contrato › Edit, um modelo **sem minuta DOCX** e **com HTML antigo** (`ModeloContrato.HtmlModelo`) abre no editor já convertido para Word. A pessoa revisa ali mesmo e clica em Salvar, e a conversão vira a versão 1 da minuta. Depois disso, o modelo segue o fluxo normal do DOCX.

## Como era antes
- Até 27/10/2026, o HTML era o modelo, e o PdfSharp gerava o contrato.
- Depois, o DOCX virou o único modelo, e o HTML ficou parado no banco.
- Em 19/11/2026, o primeiro desenho baixava um `.html` para converter no Word. O usuário descartou essa versão porque queria tudo dentro da ferramenta.

## O que muda
| Arquivo | Mudança | Por quê |
|---|---|---|
| `Contrato.SistemaVenda/Docx/ModeloHtmlParaDocx.cs` | novo | HTML antigo → DOCX (R1–R6) |
| `Contrato.SistemaVenda/Docx/ConversorHtmlDocx.cs` | edit | Entende `page-break-before: always` (R5) |
| `Contrato.SistemaVenda/Contrato.SistemaVenda.csproj` | edit | Inclui o arquivo novo |
| `UI.WebMvc.SistemaVenda/Controllers/Venda/ContratoController.cs` | edit | Action `MinutaDoModeloHtml(id)`; `Edit` preenche `TemModeloHtmlAntigo` |
| `UI.WebMvc.SistemaVenda/Models/Venda/ModeloContratoMdl.cs` | edit | `TemModeloHtmlAntigo` |
| `UI.WebMvc.SistemaVenda/Views/Contrato/Edit.cshtml` | edit | Aviso + abre a conversão no editor ao carregar |
| `DAL.SistemaVenda/Context/ModeloContrato.cs` | edit | Comentário: não remover `HtmlModelo` |
| `BLL.Server.SistemaVenda.Tests/ContratoDocx/ModeloHtmlParaDocxTests.cs` | novo | Testes |

## Fluxo
```
Contrato › Edit/{id}  (modelo sem minuta DOCX e com HtmlModelo)
→ Edit.cshtml › abrirMinuta(MinutaDoModeloHtml)                  ● ao carregar a página
  → ContratoController.MinutaDoModeloHtml(id)                    ● HtmlModelo vazio = 404
    → LeitorDeTags.DaEmpresa(codigo)                             ● tags da empresa (subdomínio)
    → ModeloHtmlParaDocx.Converter(html, tags)
      → PrepararHtml: TrocarTags → AplicarCss → MarcarQuebrasDePagina   ● R1–R4
      → ConversorHtmlDocx.ConverterBlocos(body)                  ● R5
      → DOCX A4, margens de 2 cm, Calibri 11                     ● R6
  ← DOCX → MinutaDocx.abrir → editor
Salvar → Edit (POST) → SalvarMinutaDocx                          ● vira a versão 1, sem mudança no salvar
```

## Regras
- R1: `<NOME></NOME>`, `&lt;NOME&gt;` e `&lt;NOME&gt;&lt;/NOME&gt;` viram `{{NOME}}`. Isso só vale para os nomes que o `LeitorDeTags` devolve para a empresa. O resto fica como está: o `<title></title>`, as células vazias e as tags que nenhum Service preenche (como `1_FASE_DE_OBRAS`). O gerador antigo também não preenchia essas tags.
- R2: As regras do `<style>` vão para o `style` de cada elemento. Seletores aceitos: `tag`, `.classe`, `tag.classe` e a combinação de descendentes (`.tabela td`). Seletores com `:`, `>`, `+`, `~`, `[` ou `#` são ignorados.
- R3: A ordem segue a cascata: menos específico primeiro (10 por classe, 1 por tag), depois a ordem no CSS, e o `style` do próprio elemento por último. `!important` é ignorado.
- R4: Filho do `<body>` com a classe `secao` começa em página nova, e o que vem depois dele também, como no gerador antigo. A primeira seção do documento não ganha quebra.
- R5: `page-break-before: always` num bloco faz o primeiro parágrafo dele começar em página nova. Se o bloco começa com tabela, entra um parágrafo vazio com a quebra antes dela.
- R6: A página é A4 com margens de 2 cm, em Calibri 11. As fontes Humanist 777 não existem nos computadores, e o CSS dos modelos já lista Calibri como alternativa.

## Limites (ajustar no editor ou no Word)
- O `margin` e o `padding` do CSS são ignorados, então o espaçamento entre parágrafos fica menor que no PDF antigo.
- A largura das colunas só segue o HTML quando a 1ª linha informa a largura de todas as células. Senão, as colunas ficam iguais.
- Imagens (`<img>`) são descartadas. A borda de página (`com-borda`) e a numeração (`sem-paginacao`) eram desenhadas pelo PdfSharp e não existem mais.
- Comentários HTML (`<!-- -->`) são descartados.
- Se o editor estiver aberto ao salvar, o DOCX entra como versão nova. Se a pessoa só quiser mudar o nome do modelo, também cria a versão 1, porque a conversão já está aberta.

## Validação feita (2026-11-19)
Com o `Content/modelo.html` do commit `HEAD` e as tags do Service padrão:
- 0 erros no `OpenXmlValidator`.
- As 90 tags visíveis viraram `{{}}`, e o `PreenchedorDocx` preencheu todas.
- O Word gerou 19 páginas. O PDF foi conferido a olho: títulos, negrito e sublinhado vindos das classes, tabelas com borda, linhas de assinatura e "DAS ASSINATURAS" em página nova.

## Como rodar os testes
```
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" BLL.Server.SistemaVenda.Tests\BLL.Server.SistemaVenda.Tests.csproj /restore /p:Configuration=Debug
vstest.console.exe BLL.Server.SistemaVenda.Tests\bin\Debug\net472\BLL.Server.SistemaVenda.Tests.dll /TestCaseFilter:"FullyQualifiedName~ContratoDocx"
```
Deploy: rodar `/Migration/ExecutarMigracoes` antes, porque sem a tabela `ModeloContratoDocx` a tela Edit cai na home. Conferir antes o `GerarScript`.

## Antes de produção
- Backup da coluna em cada banco de empresa, por exemplo `SELECT Codigo, HtmlModelo INTO ModeloContratoHtmlBackup FROM ModeloContrato`.
- Nunca remover `HtmlModelo` da entidade, por causa do `AutomaticMigrationDataLossAllowed = true`.
