# Plano de testes: Modelo antigo (HTML) aberto como minuta DOCX

| ID | Regra | Dado | Quando | Então | Tipo | Status |
|---|---|---|---|---|---|---|
| TC-1 | R1 | `<LOTE></LOTE>`, `<quadra> </quadra>`, `<B3_VALOR_ENTRADA></B3_VALOR_ENTRADA>` | `PrepararHtml` | `{{LOTE}}`, `{{QUADRA}}`, `{{B3_VALOR_ENTRADA}}` — `Tag_antiga_da_empresa_vira_chaves_duplas_com_o_nome_do_codigo` | unidade | ✅ |
| TC-2 | R1 | `<title></title>`, `<td></td>`, `<NAO_EXISTE></NAO_EXISTE>` | `PrepararHtml` | nenhum `{{` — `Html_vazio_de_verdade_e_tag_que_a_empresa_nao_tem_nao_viram_tag` | unidade | ✅ |
| TC-3 | R1 | `&lt;LOTE&gt;`, `&lt;QUADRA&gt;&lt;/QUADRA&gt;`, `&lt;b&gt;` | `PrepararHtml` | `{{LOTE}}`, `{{QUADRA}}`, `&lt;b&gt;` intacto — `Tag_escapada_pelo_summernote_tambem_vira_chaves_duplas` | unidade | ✅ |
| TC-4 | R2, R3 | `.b`, `td, th`, `.tabela td`, `p:not(.x)` + style próprio | `PrepararHtml` | `p`: `font-weight: bold;color: #123456`; `td`: `border...;text-align: right`; `:not` ignorado — `Css_do_style_vai_para_o_elemento_na_ordem_da_cascata` | unidade | ✅ |
| TC-5 | R4 | capa, 2 seções, conteúdo final | `PrepararHtml` | 3 quebras; a capa fica junta — `Secao_comeca_em_pagina_nova_e_o_que_vem_depois_dela_tambem` | unidade | ✅ |
| TC-6 | R4 | seção como primeiro elemento | `PrepararHtml` | nenhuma quebra — `Primeira_secao_do_documento_nao_cria_pagina_em_branco` | unidade | ✅ |
| TC-7 | R1–R6 | seção com texto e seção que começa com tabela | `Converter` → `PreenchedorDocx` | DOCX sem erro no `OpenXmlValidator`; quebra no parágrafo e antes da tabela; tag em negrito; preenchido sem `{{` — `Modelo_vira_um_docx_valido_que_o_preenchimento_entende` | unidade | ✅ |
| TC-8 | R1–R6 | `Content/modelo.html` (HEAD) | `Converter` → Word → PDF | 0 erros de OOXML; 90 tags preenchidas; 19 páginas conferidas a olho | manual (script) | ✅ 2026-11-19 |
| TC-9 | — | site rodando, Administrador, modelo com HTML e sem DOCX | Contrato › Edit | aviso de conversão; o editor abre sozinho com o contrato; o painel de tags funciona; Salvar cria a versão 1 e, ao voltar, aparece "Minuta atual · versão 1" | manual | ⬜ |
| TC-10 | — | modelo sem HTML e sem DOCX | Contrato › Edit | aviso "ainda não tem minuta DOCX"; o editor não abre | manual | ⬜ |
