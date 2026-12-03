# Trabalho N3 · O Barbeiro Dorminhoco

| | |
|---|---|
| **Aluno** | Rogger Martins Guimarães |
| **Problema** | 4 · Barbeiro Dorminhoco (Dijkstra, 1965) · referência: Aula 10 |
| **Disciplina** | Desenvolvimento para Concorrência (ESW240) · UniRV · 7º período |
| **Ambiente** | C# · .NET 10 · aplicação console |

## Sumário

1. [Como executar](#1-como-executar)
2. [O problema](#2-o-problema)
3. [Soluções ingênuas](#3-soluções-ingênuas)
4. [Solução ideal](#4-solução-ideal)
5. [As verificações automáticas](#5-as-verificações-automáticas)
6. [Comparação de desempenho](#6-comparação-de-desempenho)
7. [Estrutura do projeto](#7-estrutura-do-projeto)
8. [Ferramentas de IA usadas](#8-ferramentas-de-ia-usadas)

---

## 1. Como executar

É preciso ter o **.NET 10 SDK** instalado.

```bash
git clone https://github.com/RoGeriN1327/barbeiro-dorminhoco.git
cd barbeiro-dorminhoco
dotnet run          # abre o menu
dotnet run -- 4     # roda direto a opção 4, sem menu
```

| Opção | O que faz | O que você vai ver |
|---|---|---|
| **1** | Ingênua 1 · sem controle de concorrência | **Race condition**: linhas vermelhas `!! (RACE CONDITION)`, vários clientes na cadeira do barbeiro e `[ERRO]` no relatório |
| **2** | Ingênua 2 · `lock` + laço infinito | **Espera ocupada**: o barbeiro pergunta dezenas de milhões de vezes se tem cliente e o relatório dá `[ERRO]` na CPU |
| **3** | Ingênua 3 · campainha sem memória (`Monitor.Pulse`) | **Lost wakeup**: avisos se perdem, o barbeiro dorme com 3 clientes esperando e o programa só acaba pelo prazo de 8 s |
| **4** | Solução ideal · `SemaphoreSlim` + `lock` | Todas as verificações `[OK]`; o programa termina sozinho, sem Ctrl+C |
| **5** | Comparar desempenho | Roda Ingênua 2, Ingênua 3 e Ideal 3 vezes cada, sem log, e mostra uma tabela com tempo, clientes atendidos por segundo e CPU |
| **0** | Sair | |

Todo o cenário (número de clientes, cadeiras, tempos de chegada e de corte, janela da corrida, prazos) fica em um único lugar: [`Config.cs`](Config.cs).

Cada linha do log tem horário e autor, por exemplo:

```
[00:01.051] Cliente 05 · foi chamado e sentou na cadeira do barbeiro
```

---

## 2. O problema

### Cenário

Uma barbearia tem **1 barbeiro**, **1 cadeira de corte** e **3 cadeiras de espera**. Chegam **20 clientes** em instantes aleatórios (`Random.Shared`), depois de a barbearia ficar 1 s vazia.

- Sem clientes, o barbeiro dorme na própria cadeira.
- O cliente que chega e encontra o barbeiro dormindo o acorda.
- Se o barbeiro estiver ocupado e houver cadeira livre, o cliente senta e espera.
- Se as 3 cadeiras estiverem ocupadas, o cliente **desiste** e vai embora.

### Quem são as threads

| Thread | Quantidade | O que faz |
|---|---|---|
| **Barbeiro** | 1 `Task` | Thread servidora: dorme enquanto não há clientes, chama o próximo, corta o cabelo e repete. |
| **Cliente** | 20 `Task`s | Chega em um instante aleatório, olha a sala, senta e espera ou desiste, é atendido e vai embora. |

Todas são criadas em [`Barbearia.cs`](Barbearia.cs) com `TaskCreationOptions.LongRunning` (thread dedicada), porque passam a maior parte do tempo bloqueadas em `Sleep`/`Wait` e, no ThreadPool, atrasariam a chegada dos clientes.

### Quais recursos elas disputam

| Recurso | Quem disputa | Por quê |
|---|---|---|
| **Contador de cadeiras de espera** (`_esperando`) | Clientes entre si e com o barbeiro | Decide se ainda há vaga. Ler e depois gravar sem proteção é um *check-then-act*. |
| **Cadeira do barbeiro** | Clientes que estão esperando | Só um cliente pode ser atendido por vez. |
| **O sinal "chegou cliente" / "próximo!"** | Cliente → barbeiro e barbeiro → cliente | Se o aviso se perde, o barbeiro dorme com gente esperando; se o chamado é visto por dois clientes, dois sentam na cadeira. |
| **CPU** | Barbeiro (quando espera) | Um barbeiro que "espera" perguntando sem parar gasta processamento sem fazer nada útil. |

### As 4 regras de uma barbearia segura

1. **Corte exclusivo** · apenas um cliente é atendido por vez.
2. **Fila limitada** · nunca mais de 3 clientes na sala de espera; o 4º desiste.
3. **Repouso real** · sem clientes, o barbeiro dorme sem gastar CPU.
4. **Despertar exato** · nenhum aviso de chegada se perde; todo cliente que sentou é atendido.

Cada solução ingênua quebra uma regra diferente, e a ideal cumpre as quatro:

| Solução | Regra 1 | Regra 2 | Regra 3 | Regra 4 | Problema |
|---|:-:|:-:|:-:|:-:|---|
| Ingênua 1 | ❌ | ❌ | ✅ | ✅ | race condition |
| Ingênua 2 | ✅ | ✅ | ❌ | ✅ | espera ocupada |
| Ingênua 3 | ✅ | ✅ | ✅ | ❌ | lost wakeup |
| **Ideal** | ✅ | ✅ | ✅ | ✅ | nenhum |

---

## 3. Soluções ingênuas

As três seguem o mesmo cenário ([`Barbearia.cs`](Barbearia.cs)) e só mudam a rotina do barbeiro e a do cliente. Como podem nunca terminar sozinhas, rodam com um prazo de 8 s (`Config.PrazoIngenuaMs`).

### Ingênua 1 · sem controle de concorrência → race condition

Código: [`Solucoes/Ingenua1SemControle.cs`](Solucoes/Ingenua1SemControle.cs)

**O que ela faz.** Todo o estado são campos comuns, lidos e escritos por várias threads sem `lock`. O cliente olha as cadeiras e só depois senta; o barbeiro chama o próximo ligando uma flag `_chamando`, e o cliente que vê a flag a desliga.

```csharp
int vistos = _esperando;                  // 1. olha
if (vistos >= Config.CadeirasEspera) { /* desiste */ }
Thread.Sleep(Config.JanelaCorridaMs);      // janela entre olhar e sentar
_esperando++;                              // 2. senta

while (!_chamando) { ... }                 // espera o chamado
Thread.Sleep(1);                           // outro cliente também viu o chamado
_chamando = false;
```

**Por que o problema acontece.** Ler e gravar são dois passos separados, e outra thread pode rodar entre eles:

- Com 2 cadeiras ocupadas, dois clientes leem `_esperando = 2`, os dois concluem "tem 1 vaga" e os dois sentam: **4 clientes em 3 cadeiras**.
- O barbeiro liga `_chamando = true` uma vez, mas dois ou três clientes veem `true` antes de alguém desligar: **vários clientes na cadeira do barbeiro ao mesmo tempo**.
- O cliente se considera atendido quando `_cortesFeitos` muda, então vários saem "atendidos" do mesmo corte: em uma execução, **10 atendidos com só 4 cortes**.

O `Thread.Sleep` não cria o erro, só alarga a janela que já existe entre ler e gravar, para ele aparecer em toda execução (em 10 execuções seguidas, a verificação "um corte por vez" deu `[ERRO]` nas 10).

**Resultado.** As linhas do problema aparecem em vermelho com `!! (RACE CONDITION)`, e o relatório dá `[ERRO]` em "nunca mais de 3 esperando" e "um corte por vez".

![Log da Ingênua 1](docs/ingenua1.png)

### Ingênua 2 · `lock` + laço infinito → espera ocupada

Código: [`Solucoes/Ingenua2EsperaOcupada.cs`](Solucoes/Ingenua2EsperaOcupada.cs)

**O que mudou.** A fila de espera passa a ficar dentro de `lock (_trava)`. Olhar e sentar viram uma operação só, e o barbeiro tira um cliente por vez da fila. As regras 1 e 2 passam a ser cumpridas.

**O problema.** O barbeiro não tem como dormir. Ele fica neste laço:

```csharp
while (!ct.IsCancellationRequested)               // o while (true) do slide
{
    lock (_trava) { if (_fila.Count > 0) proximo = _fila.Dequeue(); }
    if (proximo is null) { voltas++; continue; }  // 0 clientes: pergunta de novo, JÁ!
    ...
}
```

**Por que acontece.** `lock` só garante exclusão mútua; ele não tem como "esperar até ter cliente". Sem um mecanismo de bloqueio, a única forma de saber se alguém chegou é perguntar de novo, e o barbeiro pergunta o tempo todo.

**Resultado.** Só no 1 s em que a barbearia fica vazia, o barbeiro perguntou **mais de 40 milhões de vezes** se havia cliente, e o processo usou **43% de um núcleo** em média. Para comparar, a solução ideal usa 1% a 5%. A cada volta ele ainda pega o `lock`, disputando a "porta" com os clientes que querem sentar. O relatório dá `[ERRO]` na verificação de repouso real.

![Log da Ingênua 2](docs/ingenua2.png)

### Ingênua 3 · campainha sem memória → lost wakeup

Código: [`Solucoes/Ingenua3SinalPerdido.cs`](Solucoes/Ingenua3SinalPerdido.cs)

**O que mudou.** O barbeiro passa a dormir de verdade em `Monitor.Wait`, então a CPU cai para perto de 0% (regra 3 cumprida). A ideia ingênua é "cada cliente toca a campainha uma vez, então eu acordo uma vez por cliente":

```csharp
// cliente, depois de sentar
lock (_campainha) { Monitor.Pulse(_campainha); }

// barbeiro
lock (_campainha) { Monitor.Wait(_campainha); }   // dorme até tocar
// tira UM cliente da fila, corta e volta a dormir sem olhar a fila
```

**Por que acontece.** `Monitor.Pulse` só acorda quem **já está** em `Monitor.Wait`; o sinal não fica guardado. Os clientes que chegam enquanto o barbeiro está cortando tocam a campainha, mas ninguém está esperando, e o toque some. Ao terminar o corte, o barbeiro volta a dormir com 3 clientes na sala, e eles esperam para sempre: **impasse**.

**Resultado.** O log mostra em vermelho cada toque perdido e, no fim, `IMPASSE: dormiu o tempo todo com 3 cliente(s) esperando`. O programa só termina por causa do prazo de 8 s, e o relatório dá `[ERRO]` em "atendidos + desistentes = 20" (1 + 16 = 17: faltam os 3 que nunca foram chamados).

![Log da Ingênua 3](docs/ingenua3.png)

---

## 4. Solução ideal

Código: [`Solucoes/SolucaoIdeal.cs`](Solucoes/SolucaoIdeal.cs)

### Ferramenta usada

**Dois `SemaphoreSlim(0)` e um contador protegido por `lock`**, a ferramenta indicada no enunciado (Aula 10).

| Variável | Tipo | Papel |
|---|---|---|
| `_esperando` + `_trava` | `int` protegido por `lock` | Controla as 3 cadeiras: olhar e sentar viram uma operação atômica. |
| `_clientes` | `SemaphoreSlim(0)` | Conta os clientes esperando. O cliente faz `Release()`; o barbeiro faz `Wait()` e dorme se o contador for 0. |
| `_barbeiro` | `SemaphoreSlim(0)` | "Próximo!". O barbeiro faz `Release()` uma vez por corte; só um cliente passa do `Wait()`. |
| `_corteTerminado`, `_clienteSaiu` | `SemaphoreSlim(0)` | Aperto de mão do fim do corte (o *customerDone / barberDone* de Downey, 2016). |

```csharp
// cliente
lock (_trava)                                   // olhar e sentar: uma operação só
{
    if (_esperando >= Config.CadeirasEspera) { /* desiste */ return; }
    _esperando++;
}
_clientes.Release();                            // avisa o barbeiro: o aviso fica CONTADO
_barbeiro.Wait();                               // espera a vez dormindo
lock (_trava) { _esperando--; }                 // levanta da espera e vai para a cadeira
_corteTerminado.Wait();                         // espera o corte acabar
_clienteSaiu.Release();                         // libera a cadeira

// barbeiro
_clientes.Wait(ct);                             // dorme se não há clientes: 0% de CPU
_barbeiro.Release();                            // libera exatamente UM cliente
Thread.Sleep(tempo);                            // corta
_corteTerminado.Release();
_clienteSaiu.Wait();                            // só chama o próximo com a cadeira livre
```

### Por que ela resolve o problema

| Regra | Ferramenta | Como garante |
|---|---|---|
| 1 · corte exclusivo | `_barbeiro` + `_corteTerminado` / `_clienteSaiu` | Um `Release()` em `_barbeiro` deixa passar **um** cliente. O barbeiro só dá o próximo `Release()` depois de `_clienteSaiu.Wait()`, ou seja, com a cadeira vazia. |
| 2 · fila limitada | `lock (_trava)` | O teste `_esperando >= 3` e o `_esperando++` acontecem dentro do mesmo `lock`. Nenhum outro cliente consegue olhar a sala entre os dois passos. |
| 3 · repouso real | `_clientes.Wait(ct)` | `Wait()` com contador 0 **bloqueia** a thread: o sistema operacional a tira da CPU até alguém dar `Release()`. Nenhuma pergunta repetida. |
| 4 · despertar exato | `_clientes.Release()` | O semáforo **conta** os `Release()`. Se 3 clientes chegam enquanto o barbeiro corta, o contador vai a 3, e ele atende os 3 sem voltar a dormir. `Monitor.Pulse` não tinha essa memória. |

### O que acontece sem ela

Cada peça da ideal existe para evitar um problema que as ingênuas mostraram na prática:

| Se tirar... | Acontece | Comprovado em |
|---|---|---|
| o `lock (_trava)` do contador | dois clientes veem a mesma vaga e sentam 4 em 3 cadeiras | Ingênua 1 (`[ERRO]` na sala de espera) |
| o `_barbeiro` (um `Release()` por corte) e usar uma flag | vários clientes respondem ao mesmo chamado e sentam juntos na cadeira | Ingênua 1 (`[ERRO]` em um corte por vez) |
| o `_clientes.Wait()` e só perguntar a fila em laço | o barbeiro gira dezenas de milhões de vezes e gasta ~43% de um núcleo | Ingênua 2 (`[ERRO]` no repouso real) |
| o contador do semáforo e usar `Monitor.Pulse` | os avisos de quem chega durante um corte se perdem e o barbeiro dorme com clientes esperando | Ingênua 3 (`[ERRO]` em atendidos + desistentes) |
| o par `_corteTerminado` / `_clienteSaiu` | o barbeiro chamaria o próximo enquanto o anterior ainda está sentado, e por um instante haveria 2 na cadeira | verificação "um corte por vez" |

### Termina sozinha

A ideal roda **sem prazo** (`Config.PrazoIdeal = Timeout.Infinite`). Como todo cliente que sentou é atendido, as 20 `Task`s de clientes terminam. Então a `Barbearia` cancela o `CancellationTokenSource`, e o `_clientes.Wait(ct)` do barbeiro sai com `OperationCanceledException`, o barbeiro "fecha a barbearia" e o programa acaba. Se a solução travasse, o programa ficaria parado: não há prazo escondendo um erro.

### Resultado

Em várias execuções seguidas, as 4 verificações deram `[OK]` todas as vezes, com 3% a 6% de CPU e cerca de 2,6 s no total. O número de atendidos varia (6 a 8) porque os clientes chegam em instantes aleatórios.

![Relatório da solução ideal](docs/ideal.png)

---

## 5. As verificações automáticas

O relatório ([`Infra/Relatorio.cs`](Infra/Relatorio.cs)) imprime as 3 verificações do enunciado e uma 4ª para a regra 3:

| # | Verificação | O que prova | Quem dá `[ERRO]` |
|---|---|---|---|
| 1 | **atendidos + desistentes = 20** | Nenhum cliente sumiu ou ficou sem resposta. | Ingênua 3 |
| 2 | **nunca mais de 3 clientes esperando** | A maior ocupação real da sala de espera foi ≤ 3. | Ingênua 1 |
| 3 | **um corte por vez** | Nunca houve mais de 1 cliente na cadeira do barbeiro. | Ingênua 1 |
| 4 | **repouso real** (extra) | O processo usou no máximo 20% de um núcleo em média (`Process.TotalProcessorTime`). | Ingênua 2 |

As medições não usam as variáveis da própria solução, que na Ingênua 1 estão erradas. Elas vêm de uma classe de instrumentação separada, [`Infra/Estatisticas.cs`](Infra/Estatisticas.cs), que usa `Interlocked` em cada entrada e saída (sala de espera, cadeira do barbeiro, atendidos, desistentes). Assim o relatório mede o que realmente aconteceu, mesmo quando a solução "acha" outra coisa.

---

## 6. Comparação de desempenho

A opção 5 ([`Infra/Comparador.cs`](Infra/Comparador.cs)) roda cada solução 3 vezes (`Config.RodadasComparacao`) **sem log**, porque escrever no console custaria mais que a própria concorrência e esconderia a diferença. A tabela mostra a média de tempo total, clientes atendidos por segundo e uso de CPU. A Ingênua 1 fica de fora porque o número de atendidos dela não é confiável (conta vários clientes no mesmo corte).

![Comparação de desempenho](docs/comparacao.png)

| Solução | Tempo médio | Atendidos/s | CPU média | % de 1 núcleo | Verificações `[OK]` |
|---|--:|--:|--:|--:|--:|
| Ingênua 2 · espera ocupada | 2,61 s | 2,56 | 1,06 s | 41% | 9/12 |
| Ingênua 3 · lost wakeup | 8,06 s | 0,12 | 0,05 s | 1% | 9/12 |
| **Ideal** | **2,63 s** | **2,54** | **0,04 s** | **1%** | **12/12** |

**Conclusões:**

- **Ingênua 2 x Ideal:** atendem no mesmo ritmo (≈2,5 clientes/s, porque o gargalo é o tempo de corte, não a sincronização), mas a Ingênua 2 gasta **mais de 25 vezes mais CPU** (1,06 s contra 0,04 s) só perguntando se tem cliente. Esperar bloqueado em um semáforo é de graça; esperar em laço não é.
- **Ingênua 3 x Ideal:** as duas dormem de verdade (≈1% de CPU), mas a Ingênua 3 perde os avisos, atende 1 cliente e fica travada até o prazo de 8 s: **20 vezes menos clientes por segundo**.
- Só a ideal é ao mesmo tempo correta (12/12 verificações), rápida e econômica.

---

## 7. Estrutura do projeto

Uma classe por responsabilidade (requisito 9). Os objetos de `lock` são campos `private readonly object` no objeto compartilhado (a instância da solução).

| Arquivo | Responsabilidade |
|---|---|
| [`Program.cs`](Program.cs) | Menu (requisito 8). Também aceita a opção como argumento: `dotnet run -- 4`. |
| [`Config.cs`](Config.cs) | Todo o cenário em um único lugar (requisito 1). |
| [`Barbearia.cs`](Barbearia.cs) | Cenário comum: cria o barbeiro e os 20 clientes como `Task` com chegada aleatória (requisito 2), espera todos, fecha a barbearia e chama o relatório. Cada solução só implementa `RotinaBarbeiro` e `RotinaCliente`. |
| [`Solucoes/Ingenua1SemControle.cs`](Solucoes/Ingenua1SemControle.cs) | Ingênua 1 · race condition. |
| [`Solucoes/Ingenua2EsperaOcupada.cs`](Solucoes/Ingenua2EsperaOcupada.cs) | Ingênua 2 · espera ocupada. |
| [`Solucoes/Ingenua3SinalPerdido.cs`](Solucoes/Ingenua3SinalPerdido.cs) | Ingênua 3 · lost wakeup. |
| [`Solucoes/Ficha.cs`](Solucoes/Ficha.cs) | A ficha do cliente na fila das Ingênuas 2 e 3 (eventos "chamado", "corte terminado" e "levantou"). |
| [`Solucoes/SolucaoIdeal.cs`](Solucoes/SolucaoIdeal.cs) | Solução ideal · `SemaphoreSlim` + `lock`. |
| [`Infra/Logger.cs`](Infra/Logger.cs) | Log de cada evento com horário e autor (requisito 5). |
| [`Infra/Estatisticas.cs`](Infra/Estatisticas.cs) | Contadores reais com `Interlocked` (instrumentação, fora da solução). |
| [`Infra/Relatorio.cs`](Infra/Relatorio.cs) | Relatório com contadores e verificações `[OK]`/`[ERRO]` (requisito 6). |
| [`Infra/Comparador.cs`](Infra/Comparador.cs) | Comparação de desempenho, opção 5 (requisito 8). |
| [`docs/`](docs) | Prints de cada solução. |

### Histórico das entregas

| Entrega | O que entrou |
|---|---|
| 0 e 1 | Estudo do problema, cenário, logger e Ingênua 1 |
| 2 | Ingênuas 2 e 3, menu e contadores do relatório |
| 3 | Solução ideal, verificações completas e comparação de desempenho |
| Final | README completo, organizado por solução |

---

## 8. Ferramentas de IA usadas

- **Claude (Anthropic)** · apoio na geração do código e na redação do README. As explicações foram revisadas e os resultados (prints, números da comparação) vêm de execuções reais do projeto.
