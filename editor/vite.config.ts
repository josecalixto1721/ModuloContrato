import react from '@vitejs/plugin-react'
import { defineConfig, type Plugin } from 'vite'

// A régua do editor usa polegadas, e a tela pronta (<DocxEditor>) não deixa escolher a unidade:
// só montando o editor peça por peça. Este plugin troca para centímetros o padrão das duas réguas
// da tela pronta (DocxEditor.HorizontalRuler e VerticalRuler: unit: e.unit ?? "inch") no código do
// @docx-editor.dev/react. Se uma versão nova do editor mudar esse trecho, o build para, em vez de
// voltar para polegadas sem aviso.
// Só vale no build; o "bun run dev" continua em polegadas.
function reguaEmCentimetros(): Plugin {
  const padrao = /unit:([A-Za-z_$][\w$]*)\.unit\?\?"inch"/g
  let trocou = false

  return {
    name: 'regua-em-centimetros',
    apply: 'build',
    transform(codigo, id) {
      if (!/@docx-editor\.dev[\\/]react[\\/]dist[\\/]index\.mjs$/.test(id)) return null

      const achados = codigo.match(padrao)?.length ?? 0
      if (achados !== 2)
        this.error(`Régua em cm: esperava 2 réguas em polegadas no @docx-editor.dev/react e achei ${achados}. Revise o reguaEmCentimetros (vite.config.ts).`)

      trocou = true
      return { code: codigo.replace(padrao, 'unit:$1.unit??"cm"'), map: null }
    },
    buildEnd() {
      if (!trocou) this.error('Régua em cm: o código do @docx-editor.dev/react não passou pelo reguaEmCentimetros (vite.config.ts).')
    },
  }
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), reguaEmCentimetros()],
  // O React consulta essa variável; no modo biblioteca o Vite não a substitui sozinho
  define: {
    'process.env.NODE_ENV': JSON.stringify('production'),
  },
  build: {
    // O compilado vai para editor/dist (fora do git), que é o que se publica para o site carregar.
    // O conteúdo dela é apagado e recriado a cada build.
    outDir: 'dist',
    emptyOutDir: true,
    // Gera um arquivo para ser carregado com <script type="module"> (como o Summernote).
    // Não dá para usar 'iife': o motor de fontes do eigenpal usa top-level await.
    lib: {
      entry: 'src/main.tsx',
      formats: ['es'],
      fileName: () => 'editor-docx.js',
      cssFileName: 'editor-docx',
    },
    rollupOptions: {
      output: {
        // No modo biblioteca com formato 'es' o Vite não tira espaços nem quebras de linha
        // (deixava o editor-docx.js com 5,5 MB e 172 mil linhas). Aqui a compactação é completa.
        minify: true,
        // Tudo num arquivo só, em vez de 7 pedaços (o SistemaVenda guarda menos arquivos).
        codeSplitting: false,
      },
    },
  },
})
