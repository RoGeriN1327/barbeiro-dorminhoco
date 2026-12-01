namespace BarbeiroDorminhoco.Infra;

/// <summary>
/// Requisito 8: compara o desempenho das soluções (tempo total, clientes atendidos por segundo e uso de CPU).
/// Cada solução roda Config.RodadasComparacao vezes SEM log (escrever no console custaria mais que a
/// própria concorrência e esconderia a diferença) e a tabela mostra a média.
/// </summary>
public static class Comparador
{
    public static void Comparar(params (Func<Barbearia> Criar, int PrazoMs)[] solucoes)
    {
        Console.WriteLine($"===== COMPARAÇÃO DE DESEMPENHO · {Config.RodadasComparacao} rodada(s) por solução, sem log =====");

        var linhas = new List<string[]>();
        foreach (var (criar, prazoMs) in solucoes)
        {
            string nome = criar().Nome;
            Console.Write($"Rodando {nome} ");

            double tempo = 0, cpu = 0, nucleo = 0, atendidos = 0;
            int verificacoesOk = 0, verificacoesTotal = 0;
            for (int i = 0; i < Config.RodadasComparacao; i++)
            {
                var s = criar().Executar(prazoMs, silencioso: true);
                tempo += s.TempoTotal.TotalSeconds;
                cpu += s.TempoCpu.TotalSeconds;
                nucleo += s.PercentualNucleo;
                atendidos += s.Atendidos;
                var verificacoes = Relatorio.Verificacoes(s);
                verificacoesOk += verificacoes.Count(v => v.Ok);
                verificacoesTotal += verificacoes.Length;
                Console.Write('.');
            }
            Console.WriteLine();

            int n = Config.RodadasComparacao;
            linhas.Add([
                nome,
                $"{tempo / n:0.00} s",
                $"{atendidos / n:0.0}",
                $"{atendidos / tempo:0.00}",
                $"{cpu / n:0.00} s",
                $"{nucleo / n:0}%",
                $"{verificacoesOk}/{verificacoesTotal}",
            ]);
        }

        string[] cabecalho = ["Solução", "Tempo médio", "Atendidos", "Atendidos/s", "CPU média", "% de 1 núcleo", "Verificações [OK]"];
        int[] larguras = cabecalho.Select((c, i) => Math.Max(c.Length, linhas.Max(l => l[i].Length))).ToArray();

        Console.WriteLine();
        Imprimir(cabecalho, larguras);
        Console.WriteLine(string.Join("-+-", larguras.Select(l => new string('-', l))));
        foreach (var linha in linhas) Imprimir(linha, larguras);
    }

    private static void Imprimir(string[] colunas, int[] larguras) =>
        Console.WriteLine(string.Join(" | ", colunas.Select((c, i) => i == 0 ? c.PadRight(larguras[i]) : c.PadLeft(larguras[i]))));
}
