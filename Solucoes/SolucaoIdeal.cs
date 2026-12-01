using BarbeiroDorminhoco.Infra;

namespace BarbeiroDorminhoco.Solucoes;

/// <summary>
/// SOLUÇÃO IDEAL · dois SemaphoreSlim(0) e um contador protegido por lock (Aula 10 / Downey).
///
///  - _esperando + lock (_trava): olhar e sentar viram uma única operação atômica   -> regra 2 (fila limitada)
///  - _clientes  = SemaphoreSlim(0): o cliente faz Release() ao sentar; o barbeiro faz Wait() e,
///    se o contador for 0, DORME bloqueado, sem gastar CPU                         -> regra 3 (repouso real)
///    Release() fica GUARDADO no contador mesmo se o barbeiro estiver cortando     -> regra 4 (despertar exato)
///  - _barbeiro  = SemaphoreSlim(0): o barbeiro faz Release() UMA vez por corte; só um cliente
///    passa do Wait() e senta na cadeira                                           -> regra 1 (corte exclusivo)
///
/// Além dos dois semáforos principais, há o par de "aperto de mão" do fim do corte (customerDone /
/// barberDone em Downey, 2016): _corteTerminado avisa o cliente que acabou e _clienteSaiu avisa o
/// barbeiro que a cadeira está livre. Sem ele o barbeiro poderia chamar o próximo enquanto o
/// anterior ainda está sentado, e a cadeira teria 2 clientes por um instante.
///
/// Termina sozinha: todo cliente que sentou é atendido, então todas as Tasks de clientes acabam;
/// a Barbearia cancela o token e o _clientes.Wait(ct) do barbeiro sai com OperationCanceledException.
/// </summary>
public sealed class SolucaoIdeal : Barbearia
{
    public override string Nome => "IDEAL (SemaphoreSlim + lock)";

    private readonly object _trava = new();                             // protege _esperando
    private int _esperando;                                              // só lido/escrito dentro de lock (_trava)

    private readonly SemaphoreSlim _clientes = new(0);                  // clientes esperando (acorda o barbeiro)
    private readonly SemaphoreSlim _barbeiro = new(0);                  // "próximo!" (libera UM cliente)
    private readonly SemaphoreSlim _corteTerminado = new(0);            // barbeiro -> cliente: acabou o corte
    private readonly SemaphoreSlim _clienteSaiu = new(0);               // cliente -> barbeiro: cadeira livre

    protected override void RotinaBarbeiro(CancellationToken ct)
    {
        const string eu = "Barbeiro";

        while (true)
        {
            if (_clientes.CurrentCount == 0)
                Logger.Log(eu, "ninguém esperando: dorme (Wait no semáforo, CPU parada)");

            try
            {
                _clientes.Wait(ct);   // dorme até um cliente dar Release(); o aviso nunca se perde
            }
            catch (OperationCanceledException)
            {
                break;                // todos os clientes já foram embora
            }

            Logger.Log(eu, "acordou: chama o próximo cliente");
            _barbeiro.Release();      // libera exatamente UM cliente para a cadeira

            int tempo = TempoDeCorte();
            Logger.Log(eu, $"cortando cabelo ({tempo} ms)");
            Thread.Sleep(tempo);
            Stats.CorteRealizado();
            Logger.Log(eu, "terminou o corte");

            _corteTerminado.Release(); // avisa o cliente
            _clienteSaiu.Wait();       // só chama o próximo com a cadeira livre
        }

        Logger.Log(eu, "fecha a barbearia");
    }

    protected override void RotinaCliente(string eu, CancellationToken ct)
    {
        // 1. Olhar e sentar no MESMO lock (check-then-act atômico)
        lock (_trava)
        {
            if (_esperando >= Config.CadeirasEspera)
            {
                Stats.Desistiu();
                Logger.Log(eu, $"chegou, sala cheia ({_esperando}/{Config.CadeirasEspera}): desistiu e foi embora");
                return;
            }
            _esperando++;
            Stats.EntrouNaEspera();
            Logger.Log(eu, $"chegou e sentou na espera ({_esperando}/{Config.CadeirasEspera})");
        }

        // 2. Avisa o barbeiro. Se ele estiver cortando, o aviso fica contado no semáforo.
        _clientes.Release();

        // 3. Espera a vez sem gastar CPU
        _barbeiro.Wait();

        // 4. Levanta da espera e vai para a cadeira do barbeiro
        lock (_trava)
        {
            _esperando--;
            Stats.SaiuDaEspera();
        }
        int naCadeira = Stats.SentouNaCadeiraDoBarbeiro();
        Logger.Log(eu, naCadeira > 1 ? $"sentou na cadeira do barbeiro ({naCadeira} na cadeira!)" : "foi chamado e sentou na cadeira do barbeiro");

        // 5. Espera o corte terminar, levanta e libera a cadeira
        _corteTerminado.Wait();
        Stats.SaiuDaCadeiraDoBarbeiro();
        Stats.Atendido();
        Logger.Log(eu, "saiu com o cabelo cortado");
        _clienteSaiu.Release();
    }
}
