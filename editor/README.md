# editor

Código-fonte do editor de minutas DOCX usado nas telas de modelo de contrato do SistemaVenda (Create, Edit e Visualizar).
Ele embrulha o editor open source [eigenpal/docx-editor](https://github.com/eigenpal/docx-editor) (Apache-2.0) numa função JavaScript comum, `window.EditorDocx.abrir(...)`, que as telas Razor chamam como chamam o Summernote.

O site **não usa o código desta pasta**. Ele usa o resultado do build, em `editor/dist/`, que vai para o git.

## Como o SistemaVenda carrega o editor

Pelo [jsDelivr](https://www.jsdelivr.com/), que entrega arquivos de repositório **público** do GitHub para o navegador. Cada versão publicada é uma tag `editor-vN`:

```
https://cdn.jsdelivr.net/gh/josecalixto1721/ModuloContrato@editor-v1/editor/dist/editor-docx.js
```

Para publicar uma versão nova:

1. `bun run build`
2. commit e push do `editor/dist/` junto com o código
3. `git tag editor-v2` e `git push origin editor-v2`
4. no SistemaVenda, trocar `editor-v1` por `editor-v2` no `EditorDocxEndereco.cs`

Se o repositório virar **privado**, o jsDelivr para de entregar e o editor não abre no SistemaVenda. Antes disso, o editor precisa ir para outro endereço (Blob da Azure).

## Pré-requisito

[Bun](https://bun.sh) instalado.

## Comandos

```
cd editor
bun install      # só na primeira vez (ou quando mudar o package.json)
bun run dev      # página de teste em localhost (index.html)
bun run build    # gera/atualiza editor/dist/
```

Cada versão publicada ganha uma tag nova (`editor-v1`, `editor-v2`...), que entra no endereço. Endereço novo é arquivo novo para o navegador, então o cache não segura a versão antiga.

## O que vai no `dist/`

| Arquivo | De onde vem |
|---|---|
| `editor-docx.js` e `editor-docx.css` | Build do `src/`, compactado e num arquivo só (ver `rollupOptions` no `vite.config.ts`) |
| `minuta-docx.js` | `public/`: liga o editor às telas de contrato (abrir a minuta, tabela de tags, arrastar tag) |
| `VisualizarContrato.css` | `public/`: impressão do contrato na tela Visualizar |

O Vite copia o `public/` para o `dist/` sem mexer nos arquivos.

## Uso nas telas

```js
var editor = EditorDocx.abrir(elementoDiv, bytesDoDocx); // Uint8Array
var arquivo = await editor.obterArquivo();               // Blob com o DOCX editado
editor.inserirTexto('{{NOMELOTEAMENTO}}');               // escreve no cursor, como se fosse digitado
editor.fechar();                                         // tira da tela e libera memória
```

Para arrastar uma tag para dentro do editor, o elemento arrastado grava o texto com o tipo `EditorDocx.TIPO_TAG` no `dragstart` (`e.dataTransfer.setData(EditorDocx.TIPO_TAG, '{{NOME}}')`). O editor põe o cursor no ponto onde ela foi solta e escreve o texto ali. A tabela de tags das telas de contrato fica em `public/minuta-docx.js`.

## Português

Tudo o que aparece no editor fica em português (pt-BR):

| O quê | Onde |
|---|---|
| Menus, barra, diálogos, avisos e erros | Tradução oficial `ptBR` (`@docx-editor.dev/i18n`), passada em `i18n` no `src/main.tsx`. Os tamanhos de página foram trocados para cm na constante `TRADUCAO`. |
| Dicas de botão desativado que o motor manda em inglês ("nothing to undo"), nomes de estilo gravados em inglês no DOCX ("Body Text") e a etiqueta "in" dos diálogos | `src/traducao.ts`. Troca o texto na tela e nunca mexe na área do documento (`.docx-pages`). Um motivo que não esteja na lista aparece como "Ação indisponível no momento". |
| Régua em cm | Plugin `reguaEmCentimetros` no `vite.config.ts`. Só vale no `bun run build`; no `bun run dev` a régua fica em polegadas. |

Limite: os campos numéricos dos diálogos (recuos em Parágrafo, margens em Configurar página) continuam em polegadas ("pol"). A conversão é fixa no código do editor.

Ao atualizar o `@docx-editor.dev`, se o build parar com "Régua em cm: ...", a régua mudou no código do editor e o `reguaEmCentimetros` precisa ser revisto.

Pendente: os avisos de licença do eigenpal (Apache-2.0) ainda não estão no `public/`. A licença exige mantê-los junto do compilado.
