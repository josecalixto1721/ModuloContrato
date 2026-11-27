import { StrictMode, createRef } from 'react'
import { createRoot } from 'react-dom/client'
import { DocxEditor, type DocxEditorRef } from '@docx-editor.dev/react'
import { deepMerge, ptBR } from '@docx-editor.dev/i18n'
import '@docx-editor.dev/core/styles/editor.css'
import { traduzirTela } from './traducao'

// Menus, barra de ferramentas, avisos e erros do editor em português (ptBR). O locale cuida das
// datas e dos rótulos que o editor gera; ele não troca o idioma da tela. O que a tradução
// oficial não cobre fica com o traduzirTela (src/traducao.ts).
const IDIOMA = 'pt-BR'

// Tamanhos de página em cm, como a régua (ver reguaEmCentimetros no vite.config.ts).
// Fica fora dos componentes: o editor pede o mesmo objeto a cada desenho.
const TRADUCAO = deepMerge(ptBR, {
  dialogs: {
    pageSetup: {
      pageSizes: {
        letter: 'Carta (21,59 × 27,94 cm)',
        a4: 'A4 (21 × 29,7 cm)',
        legal: 'Ofício (21,59 × 35,56 cm)',
        a3: 'A3 (29,7 × 42 cm)',
        a5: 'A5 (14,8 × 21 cm)',
        b5: 'B5 (17,6 × 25 cm)',
        executive: 'Executivo (18,42 × 26,67 cm)',
      },
    },
  },
})

const TIPO_DOCX = 'application/vnd.openxmlformats-officedocument.wordprocessingml.document'

// Tipo do arrasto que a tabela de tags da tela usa. O editor só aceita soltar o que vier com ele.
const TIPO_TAG = 'application/x-tag-minuta'

function abrir(elemento: HTMLElement, bytes: Uint8Array) {
  // O "controle remoto" do editor: é por ele que pedimos o arquivo editado
  const editorRef = createRef<DocxEditorRef>()
  const root = createRoot(elemento)
  const pararTraducao = traduzirTela()

  root.render(
    <StrictMode>
      <DocxEditor ref={editorRef} document={bytes} mode="edit" i18n={TRADUCAO} locale={IDIOMA} />
    </StrictMode>,
  )

  // Escreve o texto no cursor, com a formatação do ponto onde ele está (como se fosse digitado)
  function inserirTexto(texto: string): boolean {
    const editor = editorRef.current
    if (!editor) return false

    editor.focus()
    return editor.exec({ type: 'pasteWithoutFormatting', text: texto }).ok
  }

  // O editor não informa a posição do texto sob o mouse. Para soltar a tag no ponto certo,
  // simula um clique ali: o editor põe o cursor nesse lugar e a tag entra no cursor.
  function posicionarCursor(x: number, y: number) {
    const alvo = document.elementFromPoint(x, y)
    if (!alvo) return

    const dados = { bubbles: true, cancelable: true, composed: true, clientX: x, clientY: y, button: 0, view: window }
    alvo.dispatchEvent(new PointerEvent('pointerdown', { ...dados, pointerId: 1, isPrimary: true, buttons: 1 }))
    alvo.dispatchEvent(new MouseEvent('mousedown', { ...dados, buttons: 1 }))
    alvo.dispatchEvent(new PointerEvent('pointerup', { ...dados, pointerId: 1, isPrimary: true }))
    alvo.dispatchEvent(new MouseEvent('mouseup', dados))
    alvo.dispatchEvent(new MouseEvent('click', dados))
  }

  function aoArrastarPorCima(e: DragEvent) {
    if (!e.dataTransfer?.types.includes(TIPO_TAG)) return
    e.preventDefault()
    e.stopPropagation()
    e.dataTransfer.dropEffect = 'copy'
  }

  function aoSoltar(e: DragEvent) {
    const texto = e.dataTransfer?.getData(TIPO_TAG)
    if (!texto) return
    e.preventDefault()
    e.stopPropagation()

    posicionarCursor(e.clientX, e.clientY)
    inserirTexto(texto)
  }

  // Na fase de captura: o editor tem tratamento próprio de soltar (imagens) mais para dentro
  elemento.addEventListener('dragover', aoArrastarPorCima, true)
  elemento.addEventListener('drop', aoSoltar, true)

  return {
    // Devolve o DOCX com as alterações da tela, pronto para ir num FormData
    async obterArquivo(): Promise<Blob | null> {
      const buffer = await editorRef.current?.save()
      return buffer ? new Blob([buffer], { type: TIPO_DOCX }) : null
    },

    inserirTexto,

    // Tira o editor da tela e libera a memória
    fechar() {
      elemento.removeEventListener('dragover', aoArrastarPorCima, true)
      elemento.removeEventListener('drop', aoSoltar, true)
      pararTraducao()
      root.unmount()
    },
  }
}

// Só leitura e sem barra de ferramentas: para mostrar o contrato pronto da venda.
// Zoom fixo em 100%: cada folha na tela fica com o tamanho exato do papel, e a impressão do
// navegador consegue colocar uma folha por página (ver css/VisualizarContrato.css)
function visualizar(elemento: HTMLElement, bytes: Uint8Array) {
  const root = createRoot(elemento)
  const pararTraducao = traduzirTela()

  root.render(
    <StrictMode>
      <DocxEditor document={bytes} mode="view" chrome={false} zoom={1} zoomMode={{ type: 'fixed' }} i18n={TRADUCAO} locale={IDIOMA} />
    </StrictMode>,
  )

  return {
    fechar() {
      pararTraducao()
      root.unmount()
    },
  }
}

;(window as any).EditorDocx = { abrir, visualizar, TIPO_TAG }
