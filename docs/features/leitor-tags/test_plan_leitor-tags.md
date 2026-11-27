# Plano de testes: Leitor de tags

| ID | Regra | Dado | Quando | Então | Tipo | Status |
|---|---|---|---|---|---|---|
| TC-1 | R1–R6 | todos os Services do `Contrato.SistemaVenda` | `LeitorDeTags.DoService` | nenhuma exceção; cada um tem tags padrão — `Todos_os_Services_sao_lidos_e_tem_tags_padrao` | unidade | ✅ |
| TC-2 | R3, R5, R6 | `ContratoAmisService` | `DoService` | Padrão tem `NOMELOTEAMENTO` e `C1`; Específicas tem `PARAGRAFOS_COMPRADORES` — `Service_que_usa_o_dicionario_do_abstract_...` | unidade | ✅ |
| TC-3 | R4, R5 | `ContratoGbnService` | `DoService` | Padrão tem `NOMELOTEAMENTO`, não tem `C1` — `Service_com_dicionario_proprio_...` | unidade | ✅ |
| TC-4 | R2 | `ContratoBuritiService` | `DoService` | lista tem `B3_VALOR_ENTRADA` — `Tags_montadas_com_prefixo_de_pagamento_entram` | unidade | ✅ |
| TC-5 | R7 | empresa `-1` | `DaEmpresa` | mesmas tags padrão do Buriti — `Empresa_sem_Service_proprio_...` | unidade | ✅ |
| TC-6 | R1 | Service com `AdicionarCampo("TAG_FIXA", "R$ " + ... + " / " + ...)` | `DoService` | Específicas tem `TAG_FIXA`, não tem `"R$ "` nem `" / "` — `O_nome_da_tag_e_o_primeiro_argumento_...` | unidade | ✅ |
| TC-7 | R1–R7 | `catalogo-tags.json` do commit `3f2d64e3a` | comparar com o leitor, DLL Debug e Release | 33/33 Services idênticos | manual (script) | ✅ 2026-11-18 |
| TC-8 | — | site rodando, usuário Administrador | Contrato › Edit › abrir minuta | painel lista "Tags padrão" e "Tags específicas da empresa"; arrastar insere `{{TAG}}` | manual | ⬜ |
