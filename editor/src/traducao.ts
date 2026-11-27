// Textos do editor que a tradução oficial (ptBR do @docx-editor.dev/i18n) não cobre:
// - motivos fixos em inglês que o motor devolve quando recusa um comando; a barra mostra o
//   motivo como dica (title) do botão desativado ("nothing to undo" no Desfazer);
// - nomes de estilo, que o Word grava em inglês dentro do DOCX ("Body Text");
// - poucos textos fixos da tela, como a dica das tabulações na régua.
// A troca é feita na tela, depois que o editor desenha. A área do documento (.docx-pages) nunca
// é tocada: mexer nela alteraria o próprio documento.

const MOTIVOS: Record<string, string> = {
  'nothing to undo': 'Nada para desfazer',
  'nothing to redo': 'Nada para refazer',
  'nothing is selected': 'Nada selecionado',
  'there is nothing to paste': 'Não há nada para colar',
  'the clipboard is not readable': 'Não foi possível ler a área de transferência',
  'paste requires text': 'Não há texto para colar',
  'the selection is already at the outermost level': 'A seleção já está no recuo mínimo',
  'the selection cannot indent any further': 'A seleção não pode ter mais recuo',
  'comments and tracked changes require the pro review module (@docx-editor.dev/pro)': 'Comentários e controle de alterações não estão disponíveis',
  'a comment needs a selected range': 'Selecione um trecho para comentar',
  'editor is not ready': 'O editor ainda está carregando',
  'no document is loaded': 'Nenhum documento carregado',
  'no document is open': 'Nenhum documento aberto',
  'no editor is mounted': 'O editor ainda está carregando',
  'the document is read-only': 'O documento é somente leitura',
  'the document is open for viewing': 'O documento está aberto só para leitura',
  'this document was opened for viewing': 'O documento está aberto só para leitura',
  'viewing': 'O documento está aberto só para leitura',
  'the edit was refused': 'A alteração não foi aceita',
  'refused': 'A alteração não foi aceita',
  'unsupported command': 'Comando não disponível',
  'not wired to an editor command': 'Comando não disponível',
  'a page break can only be inserted in the editable document body': 'A quebra de página só pode ser inserida no corpo do documento',
  'a section break can only be inserted in the editable document body': 'A quebra de seção só pode ser inserida no corpo do documento',
  'a table of contents can only be inserted in the editable document body': 'O sumário só pode ser inserido no corpo do documento',
  'a table can only be inserted at a caret in editable body, cell, or note text': 'A tabela só pode ser inserida no corpo do documento, numa célula ou numa nota',
  'Select a body paragraph outside a table to insert a textbox': 'Selecione um parágrafo fora de tabela para inserir a caixa de texto',
  'Textboxes can only be inserted in body editing mode': 'A caixa de texto só pode ser inserida no corpo do documento',
  'cannot insert a note reference inside a header or footer': 'Não é possível inserir nota no cabeçalho ou rodapé',
  'cannot insert a note reference inside another note': 'Não é possível inserir uma nota dentro de outra',
  'a selection cannot span two stories': 'A seleção não pode juntar partes diferentes do documento',
  'there is no hyperlink at the selection': 'Não há link na seleção',
  'there is no refreshable table of contents at the selection': 'Não há sumário para atualizar na seleção',
  'select one cell to split it': 'Selecione uma célula para dividir',
  'the cell is too narrow to split into that many columns': 'A célula é estreita demais para essa quantidade de colunas',
  'a merged cell splits only into a number of rows that divides its rows': 'A célula mesclada só pode ser dividida numa quantidade de linhas que divida as linhas dela',
  'this table has no column grid, so the cell splits only into a divisor of its columns': 'A célula só pode ser dividida numa quantidade de colunas que divida as colunas dela',
  'the cells have a tracked change; accept or reject it first': 'As células têm uma alteração controlada; aceite ou rejeite primeiro',
  'no drawing is selected': 'Nenhuma imagem selecionada',
  'the drawing is locked': 'A imagem está bloqueada',
  'the drawing size is locked': 'O tamanho da imagem está bloqueado',
  'the drawing cannot be selected': 'A imagem não pode ser selecionada',
  'crop cannot be changed on this drawing': 'O corte desta imagem não pode ser alterado',
  'position cannot be changed on this drawing': 'A posição desta imagem não pode ser alterada',
  'wrap cannot be changed on this drawing': 'A disposição do texto desta imagem não pode ser alterada',
  'image border properties are not supported yet': 'A borda de imagem ainda não está disponível',
  'natural size is unavailable for this image': 'O tamanho original desta imagem não está disponível',
  'the image change was refused': 'A alteração da imagem não foi aceita',
  'this operation is not supported for textboxes': 'Esta ação não está disponível em caixa de texto',
  'no content control at the current selection': 'Não há campo de conteúdo na seleção',
  'no content control at the selection': 'Não há campo de conteúdo na seleção',
  'wrapping several paragraphs in one content control is not supported': 'Não é possível colocar vários parágrafos num único campo de conteúdo',
  'no bookmark is named that': 'Não há indicador com esse nome',
  'the document has no bookmark with that name': 'Não há indicador com esse nome',
  'the bookmark cannot be shown': 'O indicador não pode ser exibido',
  'the Go To shortcut is turned off': 'O atalho Ir para está desativado',
  'this document defines no paragraph styles': 'Este documento não tem estilos de parágrafo',
  'watermarks are not available': 'Marca d\'água não está disponível',
  'field options are unavailable': 'As opções do campo não estão disponíveis',
  'the first section cannot link to a previous header or footer': 'A primeira seção não pode usar o cabeçalho ou rodapé anterior',
  'that header or footer could not be opened': 'Não foi possível abrir o cabeçalho ou rodapé',
  'the header or footer could not be opened': 'Não foi possível abrir o cabeçalho ou rodapé',
  'that note could not be opened': 'Não foi possível abrir a nota',
  'the note could not be opened': 'Não foi possível abrir a nota',
  'two tab stops cannot share a position': 'Duas tabulações não podem ficar na mesma posição',
  'unsafe hyperlink URL': 'Endereço de link não permitido',
  'this document declares a different editing restriction; open it in Word to change that': 'Este documento tem outra restrição de edição; altere no Word',
  // Textos fixos da tela (não passam pela tradução oficial)
  'Table size selector': 'Seletor de tamanho da tabela',
  'Custom hex color': 'Cor personalizada (hexadecimal)',
  'Single': 'Simples',
  'Double': 'Duplo',
  'Center': 'Centralizar',
  'Justify': 'Justificar',
  'Align Left': 'Alinhar à esquerda',
  'Align Right': 'Alinhar à direita',
}

// Motivo do motor que não está na lista acima: melhor um aviso genérico que uma frase em inglês
const MOTIVO_GENERICO = 'Ação indisponível no momento'

// Nomes dos estilos padrão do Word, como o Word em português mostra. O DOCX não muda.
const ESTILOS: Record<string, string> = {
  'normal': 'Normal',
  'title': 'Título',
  'subtitle': 'Subtítulo',
  'heading 1': 'Título 1',
  'heading 2': 'Título 2',
  'heading 3': 'Título 3',
  'heading 4': 'Título 4',
  'heading 5': 'Título 5',
  'heading 6': 'Título 6',
  'heading 7': 'Título 7',
  'heading 8': 'Título 8',
  'heading 9': 'Título 9',
  'body text': 'Corpo de Texto',
  'body text 2': 'Corpo de Texto 2',
  'body text 3': 'Corpo de Texto 3',
  'body text indent': 'Recuo de corpo de texto',
  'body text indent 2': 'Recuo de corpo de texto 2',
  'body text indent 3': 'Recuo de corpo de texto 3',
  'body text first indent': 'Primeiro recuo de corpo de texto',
  'body text first indent 2': 'Primeiro recuo de corpo de texto 2',
  'list paragraph': 'Parágrafo da Lista',
  'list': 'Lista',
  'list bullet': 'Lista com marcadores',
  'list number': 'Lista numerada',
  'no spacing': 'Sem Espaçamento',
  'quote': 'Citação',
  'intense quote': 'Citação Intensa',
  'caption': 'Legenda',
  'header': 'Cabeçalho',
  'footer': 'Rodapé',
  'footnote text': 'Texto de nota de rodapé',
  'endnote text': 'Texto de nota de fim',
  'plain text': 'Texto sem Formatação',
  'block text': 'Texto em bloco',
  'balloon text': 'Texto de balão',
  'annotation text': 'Texto de comentário',
  'toc heading': 'Título do Sumário',
  'toc 1': 'Sumário 1',
  'toc 2': 'Sumário 2',
  'toc 3': 'Sumário 3',
  'signature': 'Assinatura',
  'salutation': 'Saudação',
  'closing': 'Encerramento',
  'date': 'Data',
  'normal (web)': 'Normal (Web)',
}

const TABULACOES: Record<string, string> = {
  left: 'à esquerda',
  center: 'centralizada',
  right: 'à direita',
  decimal: 'decimal',
  bar: 'barra',
}

const ATRIBUTOS = ['title', 'aria-label', 'aria-description', 'aria-valuetext']

// Frase em inglês: só caracteres ASCII e alguma palavra que não existe em português
const PALAVRAS_EM_INGLES = /\b(the|is|are|not|nothing|cannot|requires?|selection|available|unavailable|already|must|only|editor|document|there|this|be|to|of|at|in|an|on|for|with|any|yet|supported)\b/i

function emIngles(texto: string): boolean {
  return /^[\x20-\x7E]+$/.test(texto) && PALAVRAS_EM_INGLES.test(texto)
}

function numero(valor: number): string {
  return valor.toFixed(2).replace('.', ',')
}

// Tradução de um texto da tela; null quando não há o que trocar
function traduzir(texto: string): string | null {
  const exato = MOTIVOS[texto.trim()]
  if (exato) return exato

  // Dica das tabulações na régua: "left tab at 1.00"" (posição em polegadas)
  const tab = /^(left|center|right|decimal|bar) tab at ([\d.]+)"$/.exec(texto)
  if (tab) return 'Tabulação ' + TABULACOES[tab[1]] + ' em ' + numero(parseFloat(tab[2]) * 2.54) + ' cm'

  // Leitura das margens na régua: "2.50 cm" / "1.00 in"
  const medida = /^(\d+)\.(\d+) (cm|in)$/.exec(texto)
  if (medida) return medida[1] + ',' + medida[2] + (medida[3] === 'cm' ? ' cm' : ' pol')

  const seletor = /^(.+) picker$/.exec(texto)
  if (seletor) return 'Seletor de ' + seletor[1].toLowerCase()

  return null
}

function noEditor(elemento: Element): boolean {
  return elemento.closest('[class*="docx-"]') !== null && elemento.closest('.docx-pages') === null
}

function desativado(elemento: Element): boolean {
  return elemento.hasAttribute('disabled') || elemento.hasAttribute('data-disabled') || elemento.getAttribute('aria-disabled') === 'true'
}

function traduzirAtributos(elemento: Element) {
  if (!noEditor(elemento)) return

  for (const nome of ATRIBUTOS) {
    const valor = elemento.getAttribute(nome)
    if (!valor) continue

    let novo = traduzir(valor)
    // Motivo do botão desativado que não está na lista
    if (!novo && nome === 'title' && desativado(elemento) && emIngles(valor)) novo = MOTIVO_GENERICO
    if (novo && novo !== valor) elemento.setAttribute(nome, novo)
  }
}

function traduzirTexto(no: Text) {
  const pai = no.parentElement
  const valor = no.nodeValue
  if (!pai || !valor || !noEditor(pai)) return

  let novo: string | null | undefined
  if (pai.closest('.docx-toolbar__style-trigger, .docx-toolbar__style-item')) novo = ESTILOS[valor.trim().toLowerCase()]
  // Etiqueta fixa das margens (Configurar página) e da distância do cabeçalho/rodapé: o valor
  // continua em polegadas, porque a conversão é fixa no editor; só a etiqueta muda
  else if (pai.matches('[class*="__unit"]') && valor.trim() === 'in') novo = 'pol'
  novo = novo ?? traduzir(valor)
  if (novo && novo !== valor) no.nodeValue = novo
}

function traduzirArvore(raiz: Node) {
  if (raiz instanceof Text) {
    traduzirTexto(raiz)
    return
  }
  if (!(raiz instanceof Element)) return
  if (raiz.closest('.docx-pages')) return

  traduzirAtributos(raiz)
  const caminho = document.createTreeWalker(raiz, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
    // Não entra na área do documento
    acceptNode: no => (no instanceof Element && no.classList.contains('docx-pages') ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT),
  })
  for (let no = caminho.nextNode(); no; no = caminho.nextNode()) {
    if (no instanceof Text) traduzirTexto(no)
    else traduzirAtributos(no as Element)
  }
}

// Acompanha a página inteira: menus, diálogos e listas do editor abrem fora do elemento dele.
// Só mexe no que está dentro de elementos "docx-" e fora da área do documento.
// Devolve a função que para de acompanhar.
export function traduzirTela(): () => void {
  traduzirArvore(document.body)

  const observador = new MutationObserver(mudancas => {
    for (const mudanca of mudancas) {
      if (mudanca.type === 'attributes') traduzirAtributos(mudanca.target as Element)
      else if (mudanca.type === 'characterData') traduzirTexto(mudanca.target as Text)
      else mudanca.addedNodes.forEach(traduzirArvore)
    }
  })
  observador.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATRIBUTOS })

  return () => observador.disconnect()
}
