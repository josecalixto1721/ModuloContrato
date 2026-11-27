using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

namespace ModuloContrato.Docx
{
    // Descobre quais tags o contrato de cada empresa preenche, lendo o código compilado (IL) dos Services:
    // as chamadas AdicionarCampo("NOME", ...) e AdicionarCampoPadrao("NOME", ...) da classe base dos
    // contratos (no SistemaVenda, o AbstractContratoService, passado no construtor) e do Service da empresa. Tags com prefixo também entram: PreencherPagamento("B3_", ...) com
    // AdicionarCampoPadrao(tag + "VALOR_ENTRADA", ...) dentro vira B3_VALOR_ENTRADA.
    //
    // Segue o caminho que o valor faz até a minuta (AbstractContratoService.ObterValoresDasTags):
    // - Service que usa o dicionário do abstract: tags do abstract + as que ele grava no dicionário do abstract.
    // - Service que sobrescreve ObterValoresDasTags (Buriti, Gbn...): só o que ele grava no próprio dicionário.
    // "Padrão" é o que também existe no abstract; "específica" é o resto.
    //
    // Nome de tag montado em tempo de execução não aparece; a exceção são os campos personalizados
    // C1..C44, que entram por regra.
    public class LeitorDeTags
    {
        // Campos personalizados da unidade: C1..C44 (ContratoGeneratorService, laço "i < 45")
        private const int CamposPersonalizados = 44;

        private readonly Type classeBase;

        private readonly ConcurrentDictionary<Type, TagsDoContrato> porService = new ConcurrentDictionary<Type, TagsDoContrato>();

        private readonly Lazy<Leitura> doAbstract;

        // classeBase: a classe abstrata dos contratos, que declara AdicionarCampo, AdicionarCampoPadrao
        // e ObterValoresDasTags. Guarde uma instância só, para o cache valer.
        public LeitorDeTags(Type classeBase)
        {
            this.classeBase = classeBase;
            doAbstract = new Lazy<Leitura>(() => Leitura.Do(classeBase, classeBase));
        }

        // Lido uma vez por Service; depois vem do cache. Não altere as listas devolvidas.
        public TagsDoContrato DoService(Type service)
        {
            return porService.GetOrAdd(service, Ler);
        }

        private TagsDoContrato Ler(Type service)
        {
            var abstrato = doAbstract.Value;
            var leitura = Leitura.Do(service, classeBase);

            var tagsDoAbstract = new HashSet<string>(abstrato.Literais.Concat(abstrato.ComPrefixo(abstrato)).Select(g => g.Tag), StringComparer.OrdinalIgnoreCase);
            AdicionarCamposPersonalizados(tagsDoAbstract);

            // Prefixos: o Service pode chamar um método com prefixo dele mesmo ou do abstract
            var gravacoes = leitura.Literais.Concat(leitura.ComPrefixo(leitura)).Concat(abstrato.ComPrefixo(leitura)).ToList();

            var impressas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool dicionarioProprio = service.GetMethod("ObterValoresDasTags", BindingFlags.Instance | BindingFlags.NonPublic).DeclaringType != classeBase;

            if (dicionarioProprio)
            {
                foreach (var g in gravacoes.Where(g => g.NoDicionarioDoService)) impressas.Add(g.Tag);
                if (leitura.GravaCamposPersonalizadosNoProprioDicionario) AdicionarCamposPersonalizados(impressas);
            }
            else
            {
                impressas.UnionWith(tagsDoAbstract);
                // Uma cópia privada de AdicionarCampoPadrao no Service grava num dicionário que ninguém lê (ex.: Infinity)
                foreach (var g in gravacoes.Where(g => !g.NoDicionarioDoService)) impressas.Add(g.Tag);
            }

            return new TagsDoContrato
            {
                Padrao = Ordenar(impressas.Where(t => tagsDoAbstract.Contains(t))),
                Especificas = Ordenar(impressas.Where(t => !tagsDoAbstract.Contains(t))),
            };
        }

        private static void AdicionarCamposPersonalizados(HashSet<string> tags)
        {
            for (int i = 1; i <= CamposPersonalizados; i++) tags.Add("C" + i);
        }

        private static List<string> Ordenar(IEnumerable<string> tags)
        {
            // C1, C2... C10 na ordem dos números; o resto em ordem alfabética
            return tags.OrderBy(t => Regex.IsMatch(t, @"^C\d+$") ? 1 : 0)
                .ThenBy(t => Regex.IsMatch(t, @"^C\d+$") ? int.Parse(t.Substring(1)) : 0)
                .ThenBy(t => t, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private class Gravacao
        {
            public string Tag;
            public bool NoDicionarioDoService; // false: grava no dicionário da classe base
        }

        // O que o IL de uma classe (e das classes geradas dentro dela, como lambdas) grava e chama.
        private class Leitura
        {
            // AdicionarCampo("NOME", ...)
            private readonly List<Gravacao> literais = new List<Gravacao>();
            // AdicionarCampo(tag + "SUFIXO", ...): método, argumento com o prefixo, sufixo
            private readonly List<Tuple<MethodBase, int, string, bool>> comPrefixo = new List<Tuple<MethodBase, int, string, bool>>();
            // Chamadas que passam texto fixo: método chamado, argumento, texto
            private readonly List<Tuple<MethodBase, int, string>> chamadasComTexto = new List<Tuple<MethodBase, int, string>>();

            public bool GravaCamposPersonalizadosNoProprioDicionario { get; private set; }

            // A classe base dos contratos (ver o construtor do LeitorDeTags).
            public Type ClasseBase { get; private set; }

            public static Leitura Do(Type tipo, Type classeBase)
            {
                var leitura = new Leitura { ClasseBase = classeBase };
                foreach (var metodo in Metodos(tipo)) new LeitorDeIL(metodo, leitura).Ler();
                return leitura;
            }

            // Tags de nome fixo gravadas por esta classe.
            public IEnumerable<Gravacao> Literais { get { return literais; } }

            // Tags com prefixo gravadas por esta classe, com os prefixos que as chamadas de chamador passam.
            public IEnumerable<Gravacao> ComPrefixo(Leitura chamador)
            {
                foreach (var modelo in comPrefixo)
                    foreach (var chamada in chamador.chamadasComTexto)
                        if (MesmoMetodo(chamada.Item1, modelo.Item1) && chamada.Item2 == modelo.Item2)
                            yield return new Gravacao { Tag = chamada.Item3 + modelo.Item3, NoDicionarioDoService = modelo.Item4 };
            }

            public void Gravou(MethodBase metodo, MethodBase adicionarCampo, Valor chave)
            {
                bool noService = adicionarCampo.DeclaringType != ClasseBase;

                if (chave.Texto != null)
                    literais.Add(new Gravacao { Tag = chave.Texto.Trim(), NoDicionarioDoService = noService });
                else if (chave.Parametro >= 0 && chave.Sufixo != null)
                    comPrefixo.Add(Tuple.Create(metodo, chave.Parametro, chave.Sufixo, noService));
                else if (chave.ChaveDeDicionario && noService)
                    GravaCamposPersonalizadosNoProprioDicionario = true;
            }

            public void Chamou(MethodBase chamado, int argumento, string texto)
            {
                chamadasComTexto.Add(Tuple.Create(chamado, argumento, texto));
            }

            private static IEnumerable<MethodBase> Metodos(Type tipo)
            {
                const BindingFlags todos = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

                foreach (var metodo in tipo.GetMethods(todos)) yield return metodo;
                foreach (var construtor in tipo.GetConstructors(todos)) yield return construtor;
                foreach (var aninhado in tipo.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    foreach (var metodo in Metodos(aninhado)) yield return metodo;
            }

            private static bool MesmoMetodo(MethodBase a, MethodBase b)
            {
                return a.MetadataToken == b.MetadataToken && a.Module == b.Module;
            }
        }

        // Um valor na pilha do IL, só com o que interessa para descobrir o nome da tag.
        private class Valor
        {
            public static readonly Valor Desconhecido = new Valor();

            public string Texto;              // ldstr
            public int Parametro = -1;        // ldarg (0 = this nos métodos de instância)
            public string Sufixo;             // parâmetro + "texto"
            public bool ChaveDeDicionario;    // KeyValuePair.Key: campos personalizados

            public static Valor Juntar(Valor a, Valor b)
            {
                // Ponto onde dois caminhos se encontram (ex.: "?:"): só fica o que os dois têm em comum
                if (a.Texto != null && a.Texto == b.Texto) return a;
                if (a.Parametro >= 0 && a.Parametro == b.Parametro && a.Sufixo == b.Sufixo) return a;
                if (a.ChaveDeDicionario && b.ChaveDeDicionario) return a;
                return Desconhecido;
            }
        }

        // Percorre o IL de um método simulando a pilha, para saber qual valor chega como 1º argumento
        // do AdicionarCampo. Não basta pegar o último texto antes da chamada: o valor da tag também
        // pode ter textos ("R$", " / ").
        private class LeitorDeIL
        {
            private static readonly OpCode[] UmByte = new OpCode[0x100];
            private static readonly OpCode[] DoisBytes = new OpCode[0x100];

            static LeitorDeIL()
            {
                foreach (var campo in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    var op = (OpCode)campo.GetValue(null);
                    if (op.Size == 1) UmByte[op.Value & 0xFF] = op;
                    else DoisBytes[op.Value & 0xFF] = op;
                }
            }

            private readonly MethodBase metodo;
            private readonly Leitura leitura;
            private readonly byte[] il;
            private readonly Type[] argumentosDoTipo;
            private readonly Type[] argumentosDoMetodo;
            private readonly Dictionary<int, List<Valor>> pilhaNoDestino = new Dictionary<int, List<Valor>>();

            public LeitorDeIL(MethodBase metodo, Leitura leitura)
            {
                this.metodo = metodo;
                this.leitura = leitura;
                il = metodo.GetMethodBody()?.GetILAsByteArray();
                argumentosDoTipo = metodo.DeclaringType.IsGenericType ? metodo.DeclaringType.GetGenericArguments() : null;
                argumentosDoMetodo = metodo.IsGenericMethod ? metodo.GetGenericArguments() : null;
            }

            public void Ler()
            {
                if (il == null) return;

                // Bloco catch/filter começa com a exceção na pilha
                foreach (var clausula in metodo.GetMethodBody().ExceptionHandlingClauses)
                {
                    if (clausula.Flags == ExceptionHandlingClauseOptions.Clause) pilhaNoDestino[clausula.HandlerOffset] = new List<Valor> { Valor.Desconhecido };
                    if (clausula.Flags == ExceptionHandlingClauseOptions.Filter)
                    {
                        pilhaNoDestino[clausula.FilterOffset] = new List<Valor> { Valor.Desconhecido };
                        pilhaNoDestino[clausula.HandlerOffset] = new List<Valor> { Valor.Desconhecido };
                    }
                }

                var pilha = new List<Valor>();
                bool alcancavel = true;
                int pos = 0;

                while (pos < il.Length)
                {
                    List<Valor> salva;
                    if (pilhaNoDestino.TryGetValue(pos, out salva))
                        pilha = alcancavel ? Juntar(pilha, salva) : new List<Valor>(salva);
                    else if (!alcancavel)
                        pilha = new List<Valor>(); // início de laço: em C# a pilha está vazia
                    alcancavel = true;

                    var op = il[pos] == 0xFE ? DoisBytes[il[pos + 1]] : UmByte[il[pos]];
                    pos += op.Size;
                    int operando = 0;
                    int[] destinos = null;

                    switch (op.OperandType)
                    {
                        case OperandType.ShortInlineBrTarget:
                            destinos = new[] { pos + 1 + (sbyte)il[pos] };
                            pos += 1;
                            break;
                        case OperandType.InlineBrTarget:
                            destinos = new[] { pos + 4 + BitConverter.ToInt32(il, pos) };
                            pos += 4;
                            break;
                        case OperandType.InlineSwitch:
                            int quantos = BitConverter.ToInt32(il, pos);
                            int fimDoSwitch = pos + 4 + 4 * quantos;
                            destinos = Enumerable.Range(0, quantos).Select(i => fimDoSwitch + BitConverter.ToInt32(il, pos + 4 + 4 * i)).ToArray();
                            pos = fimDoSwitch;
                            break;
                        case OperandType.ShortInlineI:
                        case OperandType.ShortInlineVar:
                            operando = il[pos];
                            pos += 1;
                            break;
                        case OperandType.InlineVar:
                            operando = BitConverter.ToUInt16(il, pos);
                            pos += 2;
                            break;
                        case OperandType.InlineI8:
                        case OperandType.InlineR:
                            pos += 8;
                            break;
                        case OperandType.InlineNone:
                            break;
                        default: // InlineI, InlineField, InlineMethod, InlineSig, InlineString, InlineTok, InlineType, ShortInlineR
                            operando = BitConverter.ToInt32(il, pos);
                            pos += 4;
                            break;
                    }

                    Executar(op, operando, pilha);

                    if (op == OpCodes.Leave || op == OpCodes.Leave_S) pilha.Clear();
                    if (destinos != null)
                        foreach (var destino in destinos) Lembrar(destino, pilha);

                    if (op.FlowControl == FlowControl.Branch || op.FlowControl == FlowControl.Return || op.FlowControl == FlowControl.Throw)
                        alcancavel = false;
                }
            }

            private void Executar(OpCode op, int operando, List<Valor> pilha)
            {
                if (op == OpCodes.Ldstr)
                {
                    pilha.Add(new Valor { Texto = metodo.Module.ResolveString(operando) });
                }
                else if (op == OpCodes.Ldarg_0 || op == OpCodes.Ldarg_1 || op == OpCodes.Ldarg_2 || op == OpCodes.Ldarg_3)
                {
                    pilha.Add(new Valor { Parametro = op.Value - OpCodes.Ldarg_0.Value });
                }
                else if (op == OpCodes.Ldarg_S || op == OpCodes.Ldarg)
                {
                    pilha.Add(new Valor { Parametro = operando });
                }
                else if (op == OpCodes.Dup)
                {
                    pilha.Add(Topo(pilha, 1)[0]);
                }
                else if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
                {
                    Chamar(op, metodo.Module.ResolveMethod(operando, argumentosDoTipo, argumentosDoMetodo), pilha);
                }
                else if (op == OpCodes.Calli)
                {
                    throw new NotSupportedException("calli não é suportado (" + Nome() + ").");
                }
                else if (op.FlowControl == FlowControl.Return)
                {
                    pilha.Clear();
                }
                else
                {
                    Tirar(pilha, Quantidade(op.StackBehaviourPop));
                    for (int i = Quantidade(op.StackBehaviourPush); i > 0; i--) pilha.Add(Valor.Desconhecido);
                }
            }

            private void Chamar(OpCode op, MethodBase chamado, List<Valor> pilha)
            {
                bool construtor = op == OpCodes.Newobj;
                int parametros = chamado.GetParameters().Length;
                // Índice de cada argumento no IL do método chamado (ldarg): o "this" é o 0
                int primeiro = chamado.IsStatic ? 0 : 1;
                var argumentos = Topo(pilha, parametros + (chamado.IsStatic || construtor ? 0 : 1));
                var parametrosNaPilha = argumentos.Skip(argumentos.Count - parametros).ToList();
                Tirar(pilha, argumentos.Count);

                for (int i = 0; i < parametros; i++)
                    if (parametrosNaPilha[i].Texto != null) leitura.Chamou(chamado, primeiro + i, parametrosNaPilha[i].Texto);

                if ((chamado.Name == "AdicionarCampo" || chamado.Name == "AdicionarCampoPadrao")
                    && leitura.ClasseBase.IsAssignableFrom(chamado.DeclaringType) && parametros >= 2)
                {
                    leitura.Gravou(metodo, chamado, parametrosNaPilha[0]);
                }

                var comRetorno = chamado as MethodInfo; // "call .ctor" (construtor da base) não devolve nada
                if (construtor) pilha.Add(Valor.Desconhecido);
                else if (comRetorno != null && comRetorno.ReturnType != typeof(void)) pilha.Add(Resultado(chamado, parametrosNaPilha));
            }

            private static Valor Resultado(MethodBase chamado, List<Valor> argumentos)
            {
                // tag + "SUFIXO"
                if (chamado.DeclaringType == typeof(string) && chamado.Name == "Concat" && argumentos.Count == 2
                    && chamado.GetParameters().All(p => p.ParameterType == typeof(string))
                    && argumentos[0].Parametro >= 0 && argumentos[0].Sufixo == null && argumentos[1].Texto != null)
                {
                    return new Valor { Parametro = argumentos[0].Parametro, Sufixo = argumentos[1].Texto };
                }

                // campo.Key no laço dos campos personalizados
                if (chamado.Name == "get_Key" && chamado.DeclaringType.IsGenericType
                    && chamado.DeclaringType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                {
                    return new Valor { ChaveDeDicionario = true };
                }

                return Valor.Desconhecido;
            }

            private void Lembrar(int destino, List<Valor> pilha)
            {
                List<Valor> salva;
                pilhaNoDestino[destino] = pilhaNoDestino.TryGetValue(destino, out salva) ? Juntar(salva, pilha) : new List<Valor>(pilha);
            }

            private List<Valor> Juntar(List<Valor> a, List<Valor> b)
            {
                if (a.Count != b.Count)
                    throw new InvalidOperationException("Pilha do IL com tamanhos diferentes num mesmo ponto (" + Nome() + ").");
                return a.Select((v, i) => Valor.Juntar(v, b[i])).ToList();
            }

            private List<Valor> Topo(List<Valor> pilha, int quantos)
            {
                if (pilha.Count < quantos)
                    throw new InvalidOperationException("Pilha do IL menor que o esperado (" + Nome() + ").");
                return pilha.GetRange(pilha.Count - quantos, quantos);
            }

            private void Tirar(List<Valor> pilha, int quantos)
            {
                Topo(pilha, quantos);
                pilha.RemoveRange(pilha.Count - quantos, quantos);
            }

            // Pop0 = 0, Popi = 1, Popi_popi = 2, Popref_popi_popi = 3; o mesmo para Push.
            private static int Quantidade(StackBehaviour comportamento)
            {
                string nome = comportamento.ToString();
                if (nome == "Pop0" || nome == "Push0") return 0;
                return nome.Split('_').Length;
            }

            private string Nome()
            {
                return metodo.DeclaringType.FullName + "." + metodo.Name;
            }
        }
    }
}
