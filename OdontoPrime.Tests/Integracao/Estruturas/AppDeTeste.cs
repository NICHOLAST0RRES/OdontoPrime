using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OdontoPrime.Infra.Mensageria.Inbox;
using OdontoPrime.Infra.Mensageria.Outbox;
using Microsoft.EntityFrameworkCore;
using OdontoPrime.Data;

namespace OdontoPrime.Tests;

public class AppDeTeste(string postgres, string rabbitMq, RelogioDeTeste relogio)
    : WebApplicationFactory<Program>
{
    public const string ChaveDoGestao = "chave-do-gestao-so-pra-testes-com-mais-de-32";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = postgres,
                ["Autenticacao:ChaveDeAssinatura"] = "chave-so-pra-testes-com-mais-de-32-caracteres",
                ["Autenticacao:ChaveDoGestao"] = ChaveDoGestao,
                // Os testes não usam o user-secrets da máquina: sem senha, o usuário inicial não é criado.
                ["Autenticacao:SenhaDoUsuarioInicial"] = "",
                ["RabbitMq:ConnectionString"] = rabbitMq
            }));

        builder.ConfigureTestServices(services =>
        {
            // Portão das gravações: desarmado por padrão, só o teste da corrida arma.
            services.AddSingleton<PortaoDeGravacao>();
            services.ConfigureDbContext<AppDbContext>((sp, opcoes) => opcoes.AddInterceptors(sp.GetRequiredService<PortaoDeGravacao>()));
            
            
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(relogio);

            // Os jobs não rodam sozinhos no teste: o teste chama um ciclo quando quiser.
            RemoverHostedService<RelayDaOutbox>(services);
            RemoverHostedService<ManutencaoDaOutbox>(services);
            RemoverHostedService<ConsumidorDeRespostas>(services);
        });
    }

    private static void RemoverHostedService<T>(IServiceCollection services) where T : IHostedService
        => services.Remove(services.Single(d => d.ImplementationType == typeof(T)));
}