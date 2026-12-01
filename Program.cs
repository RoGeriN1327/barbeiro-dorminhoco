using System.Text;
using BarbeiroDorminhoco;
using BarbeiroDorminhoco.Infra;
using BarbeiroDorminhoco.Solucoes;

Console.OutputEncoding = Encoding.UTF8;

// Requisito 8: menu com uma opção por solução.
// Também aceita a opção como argumento (ex.: dotnet run -- 2) para rodar direto, sem menu.
if (args.Length > 0)
{
    Executar(args[0]);
    return;
}

while (true)
{
    Console.WriteLine();
    Console.WriteLine("===== O BARBEIRO DORMINHOCO =====");
    Console.WriteLine($"1 · Ingênua 1 · sem controle de concorrência    -> race condition");
    Console.WriteLine($"2 · Ingênua 2 · lock + laço infinito             -> espera ocupada (CPU)");
    Console.WriteLine($"3 · Ingênua 3 · campainha sem memória (Pulse)    -> lost wakeup (impasse)");
    Console.WriteLine($"4 · Solução ideal (SemaphoreSlim + lock)         -> tudo [OK], termina sozinha");
    Console.WriteLine($"5 · Comparar desempenho (Ingênuas 2 e 3 x Ideal) -> tempo, atendidos/s e CPU");
    Console.WriteLine("0 · Sair");
    Console.Write("Opção: ");

    string? opcao = Console.ReadLine()?.Trim();
    if (opcao is null or "0") break;
    Executar(opcao);
}

static void Executar(string opcao)
{
    Console.WriteLine();
    switch (opcao)
    {
        case "1": new Ingenua1SemControle().Executar(Config.PrazoIngenuaMs); break;
        case "2": new Ingenua2EsperaOcupada().Executar(Config.PrazoIngenuaMs); break;
        case "3": new Ingenua3SinalPerdido().Executar(Config.PrazoIngenuaMs); break;
        case "4": new SolucaoIdeal().Executar(Config.PrazoIdeal); break;
        case "5":
            Comparador.Comparar(
                (() => new Ingenua2EsperaOcupada(), Config.PrazoIngenuaMs),
                (() => new Ingenua3SinalPerdido(), Config.PrazoIngenuaMs),
                (() => new SolucaoIdeal(), Config.PrazoIdeal));
            break;
        default: Console.WriteLine("Opção inválida."); break;
    }
}
