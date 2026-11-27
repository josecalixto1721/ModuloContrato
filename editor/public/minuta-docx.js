// Minuta DOCX nas telas de modelo de contrato (Views/Contrato/Create e Edit).
// Depende de scripts/EditorDocx/editor-docx.js, que cria window.EditorDocx.
// A tela precisa ter: #arquivoMinuta (escolher arquivo), #minutaDocxEnvio (campo escondido
// name="MinutaDocx", que vai no POST), #areaMinuta (editor + tags), #editorMinuta (área do editor),
// #tagsMinuta (tabela de tags, com data-url da action TagsDisponiveis) e #erroMinuta (mensagem).
var MinutaDocx = (function () {
    var editor = null;

    function abrir(buffer) {
        // Trocou de arquivo: fecha o editor anterior antes de abrir o novo
        if (editor) editor.fechar();

        // Editor e tabela de tags lado a lado (css/ModeloContrato.css)
        $('#areaMinuta').css('display', 'flex');
        editor = EditorDocx.abrir($('#editorMinuta')[0], new Uint8Array(buffer));
    }

    // opcoes.obrigatoria: não deixa salvar sem uma minuta aberta no editor (cadastro de modelo novo)
    function configurar(form, opcoes) {
        opcoes = opcoes || {};

        carregarTags();

        $('#arquivoMinuta').on('change', function () {
            var arquivo = this.files[0];
            if (!arquivo) return;

            $('#erroMinuta').text('');
            // O input fica escondido; o nome do arquivo aparece no campo desenhado (.ckm-file)
            $('#nomeArquivoMinuta').text(arquivo.name);
            $('#metaArquivoMinuta').text((arquivo.size / 1024).toFixed(0) + ' KB · aberto no editor abaixo');
            arquivo.arrayBuffer().then(abrir);
        });

        // No Salvar, o DOCX editado entra no campo escondido antes de o formulário seguir
        $(form).on('submit', function (e) {
            if (typeof $(form).valid === 'function' && !$(form).valid()) return;

            if (!editor) {
                if (opcoes.obrigatoria) {
                    e.preventDefault();
                    $('#erroMinuta').text('Anexe a minuta DOCX do modelo.');
                }
                return;
            }

            e.preventDefault();

            editor.obterArquivo().then(function (arquivo) {
                if (!arquivo) {
                    $('#erroMinuta').text('Não foi possível ler a minuta do editor. Abra o arquivo de novo.');
                    return;
                }

                var transferencia = new DataTransfer();
                transferencia.items.add(new File([arquivo], 'minuta.docx', { type: arquivo.type }));
                $('#minutaDocxEnvio')[0].files = transferencia.files;

                // submit() nativo não dispara este evento de novo
                form.submit();
            });
        });
    }

    // Tabela de tags ao lado do editor: as padrão (AbstractContratoService) e as do Service da empresa.
    // Arrastar uma tag para a minuta escreve "{{NOME}}" onde ela foi solta; clicar escreve no cursor.
    function carregarTags() {
        var painel = $('#tagsMinuta');

        $.getJSON(painel.data('url'))
            .done(function (tags) {
                montarTags(painel, tags);
            })
            .fail(function () {
                painel.html('<p class="tags-minuta__aviso erro"><i class="fas fa-exclamation-triangle"></i> Não foi possível carregar as tags.</p>');
            });
    }

    function montarTags(painel, tags) {
        var busca = $('<input type="search" placeholder="Buscar tag" />');

        painel.empty().append(
            $('<div class="tags-minuta__topo"></div>').append(
                '<div class="tags-minuta__titulo"><i class="fas fa-tags"></i> Tags disponíveis</div>',
                $('<div class="tags-minuta__busca"><i class="fas fa-search"></i></div>').append(busca),
                '<div class="tags-minuta__dica">Arraste a tag para a minuta, ou clique nela para inserir onde está o cursor.</div>'),
            $('<div class="tags-minuta__grupos"></div>').append(
                grupoDeTags('Tags padrão', tags.Padrao, 'Nenhuma tag padrão.'),
                grupoDeTags('Tags específicas da empresa', tags.Especificas, 'Esta empresa não tem tags específicas.')));

        busca.on('input', function () {
            var termo = $(this).val().trim().toUpperCase();

            painel.find('.tags-minuta__grupo').each(function () {
                var grupo = $(this);
                var visiveis = 0;

                grupo.find('.tag-minuta').each(function () {
                    var mostra = $(this).data('nome').toUpperCase().indexOf(termo) >= 0;
                    $(this).toggle(mostra);
                    if (mostra) visiveis++;
                });

                grupo.find('.tags-minuta__quantidade').text(visiveis);
                // Com busca, só os grupos com resultado ficam abertos; sem busca, todos
                grupo.prop('open', !termo || visiveis > 0);
            });
        });
    }

    // itens: nomes (tags do código) ou { Nome, Descricao } (tags dinâmicas; a descrição vai na dica)
    function grupoDeTags(titulo, itens, semTags) {
        itens = itens || [];

        var lista = $('<ul class="tags-minuta__lista"></ul>');
        itens.forEach(function (item) {
            var nome = typeof item === 'string' ? item : item.Nome;
            var dica = (typeof item === 'string' ? '' : item.Descricao + ' · ') + 'Arraste para a minuta ou clique para inserir no cursor';
            var tag = '{{' + nome + '}}';

            $('<li class="tag-minuta" draggable="true"></li>')
                .text(tag)
                .attr('title', dica)
                .data('nome', nome)
                .on('dragstart', function (e) {
                    var dados = e.originalEvent.dataTransfer;
                    dados.setData(EditorDocx.TIPO_TAG, tag);
                    dados.setData('text/plain', tag);
                    dados.effectAllowed = 'copy';
                })
                .on('click', function () {
                    if (!editor || !editor.inserirTexto(tag)) {
                        ToastErro('Abra a minuta no editor e clique no ponto onde a tag deve entrar.');
                    }
                })
                .appendTo(lista);
        });

        var grupo = $('<details class="tags-minuta__grupo" open></details>').append(
            $('<summary></summary>').append(
                $('<span></span>').text(titulo),
                $('<span class="tags-minuta__quantidade"></span>').text(itens.length)));

        if (itens.length === 0) {
            grupo.append($('<p class="text-muted tags-minuta__aviso"></p>').text(semTags));
        }

        return grupo.append(lista);
    }

    return { abrir: abrir, configurar: configurar };
})();
