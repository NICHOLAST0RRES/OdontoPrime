using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Data.Configurations;
using OdontoPrime.Infra.Dados;
using OdontoPrime.Infra.Interceptors;
using OdontoPrime.Infra.Mensageria;
using OdontoPrime.Infra.Mensageria.Inbox;
using OdontoPrime.Infra.Mensageria.Outbox;
using OdontoPrime.Mappings;
using OdontoPrime.Services;
using ModelContextProtocol.AspNetCore;
using OdontoPrime.Mpc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OdontoPrime.Autenticacao;
using OdontoPrime.Domain.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddAutoMapper(cfg => { }, typeof(Program).Assembly);
builder.Services.AddScoped<ConsultaService>();
builder.Services.AddScoped<IOutbox,OutboxEfCore>();    // "quem pedir IOutbox, recebe OutboxEfCore"
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<OpcoesDaClinica>(builder.Configuration.GetSection(OpcoesDaClinica.Secao));
builder.Services.AddSingleton<RelogioDaClinica>();
builder.Services.AddScoped<BloqueioService>();
builder.Services.AddScoped<AgendaService>();

builder.Services.AddOptions<OpcoesDeAutenticacao>()
    .Bind(builder.Configuration.GetSection(OpcoesDeAutenticacao.Secao))
    .ValidateDataAnnotations()
    .Validate(o => string.IsNullOrEmpty(o.ChaveDoGestao) || o.ChaveDoGestao.Length >= 32,
        "Autenticacao:ChaveDoGestao precisa ter pelo menos 32 caracteres, ou ficar vazia.")
    .ValidateOnStart();

// Três esquemas: JWT pra API (padrão), cookie pras telas da recepção e chave de serviço pro Gestão.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer()
    .AddCookie(Esquemas.Telas, cookie =>
    {
        cookie.LoginPath = "/Login";
        cookie.AccessDeniedPath = "/Login";
        cookie.Cookie.Name = "OdontoPrime.Recepcao";
        cookie.Cookie.HttpOnly = true;                 // o JavaScript da página não lê o cookie
        cookie.Cookie.SameSite = SameSiteMode.Lax;
        cookie.SlidingExpiration = false;              // vence junto com o token guardado dentro dele
    })
    .AddScheme<AuthenticationSchemeOptions, ChaveDoGestaoHandler>(Esquemas.ChaveDoGestao, _ => { });

// Configurado depois, com as opções e o relógio vindos do contêiner (nos testes, o relógio de teste).
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<OpcoesDeAutenticacao>, TimeProvider>((jwt, opcoes, relogio) =>
    {
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters = EmissorDeToken.ParametrosDeValidacao(opcoes.Value, relogio);
    });

// As telas só abrem pra um funcionário logado pelo cookie.
builder.Services.AddAuthorization(opcoes =>
{
    // As telas só abrem pra um funcionário logado pelo cookie.
    opcoes.AddPolicy(Esquemas.PoliticaDaRecepcao, politica => politica
        .AddAuthenticationSchemes(Esquemas.Telas)
        .RequireRole(Perfis.Funcionario));

    // O MCP atende funcionário e paciente, sempre por JWT (nunca pelo cookie das telas).
    // O que cada perfil pode fazer é decidido dentro das ferramentas, a partir do token.
    opcoes.AddPolicy(Esquemas.PoliticaDoMcp, politica => politica
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireRole(Perfis.Funcionario, Perfis.Paciente));

    // A rota do token por telefone só aceita o Gestão, pela chave dele (nunca por JWT nem pelo cookie).
    opcoes.AddPolicy(Esquemas.PoliticaDoGestao, politica => politica
        .AddAuthenticationSchemes(Esquemas.ChaveDoGestao)
        .RequireRole(Perfis.Servico));
});


builder.Services.AddSingleton<EmissorDeToken>();
builder.Services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
builder.Services.AddScoped<AutenticacaoService>();
builder.Services.AddScoped<UsuarioDaRequisicao>();   // quem está chamando, lido do token (usado pelas ferramentas MCP)




// Servidor MCP: mais uma porta de entrada pros mesmos casos de uso.
builder.Services.AddMcpServer()
    .WithHttpTransport(opcoes => opcoes.SessionMode = HttpServerSessionMode.StatefulForInitializeClients)
    .WithTools<FerramentasDaAgenda>()
    .WithTools<FerramentasDeConsulta>();

// Interceptors sem estado: uma instância pra aplicação inteira, criadas pelo contêiner.
builder.Services.AddSingleton<AuditoriaInterceptor>();
builder.Services.AddSingleton<SoftDeleteInterceptor>();
builder.Services.AddSingleton<TravaDaAgendaInterceptor>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
        .AddInterceptors(
            sp.GetRequiredService<AuditoriaInterceptor>(),
            sp.GetRequiredService<SoftDeleteInterceptor>(),
            sp.GetRequiredService<TravaDaAgendaInterceptor>()));

builder.Services.AddScoped<IClinicaDbContext>(sp => sp.GetRequiredService<AppDbContext>());

// background services
builder.Services.AddHostedService<RelayDaOutbox>();
builder.Services.AddHostedService<ManutencaoDaOutbox>();

// Respostas do paciente que chegam do Gestão: o consumidor ouve a fila, o processador aplica (um por mensagem).
builder.Services.AddScoped<ProcessadorDeRespostas>();
builder.Services.AddHostedService<ConsumidorDeRespostas>();


// Add services to the container.
// Todas as telas exigem login, menos o próprio login e as páginas de erro e privacidade.
builder.Services.AddRazorPages(opcoes =>
{
    opcoes.Conventions.AuthorizeFolder("/", Esquemas.PoliticaDaRecepcao);
    opcoes.Conventions.AllowAnonymousToPage("/Login");
    opcoes.Conventions.AllowAnonymousToPage("/Error");
    opcoes.Conventions.AllowAnonymousToPage("/Privacy");
});

// HttpClient usado pelas Razor Pages para consumir a própria API (mesmo processo).
// O BaseAddress é montado a partir da requisição atual, então funciona em qualquer porta/host/ambiente.
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("Api", (sp, client) =>
{
    var httpContext = sp.GetRequiredService<IHttpContextAccessor>().HttpContext!;
    client.BaseAddress = new Uri($"{httpContext.Request.Scheme}://{httpContext.Request.Host}");
}).AddHttpMessageHandler<RepassarTokenDaTela>();   // cada chamada leva o token da recepção logada
builder.Services.AddTransient<RepassarTokenDaTela>();

builder.Services.AddScoped<IPacienteApiService, PacienteApiClient>();
builder.Services.AddScoped<IProfissionalApiService, ProfissionalApiClient>();
builder.Services.AddScoped<IConsultaApiService, ConsultaApiClient>();
builder.Services.AddScoped<IConvenioApiService, ConvenioApiClient>();
builder.Services.AddScoped<ITipoProfissionalApiService, TipoProfissionalApiClient>();
builder.Services.AddScoped<ITipoAtendimentoApiService, TipoAtendimentoApiClient>();
builder.Services.AddScoped<IBloqueioApiService, BloqueioApiClient>();
builder.Services.AddScoped<IAgendaApiService, AgendaApiClient>();

var app = builder.Build();

// No docker compose não há quem rode "dotnet ef": a API cria as tabelas ao subir.
// Fora do compose (Rider, testes, produção) a configuração não existe e nada acontece.
if (app.Configuration.GetValue<bool>("Banco:AplicarMigrationsNaSubida"))
{
    using var escopo = app.Services.CreateScope();
    await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Também só no compose: um banco vazio ganha uma clínica de exemplo (convênios, pacientes, dentistas e agenda).
// Se já houver pacientes, o gerador não faz nada.
if (app.Configuration.GetValue<bool>("Banco:PopularDadosDeExemplo"))
{
    using var escopo = app.Services.CreateScope();
    var gerador = ActivatorUtilities.CreateInstance<GeradorDeDadosDeExemplo>(escopo.ServiceProvider);
    await gerador.PopularSeVazioAsync();
}

// Banco sem usuários: cria a "recepcao" com a senha da configuração. Sem senha configurada, não faz nada.
using (var escopo = app.Services.CreateScope())
{
    var senha = app.Configuration[$"{OpcoesDeAutenticacao.Secao}:SenhaDoUsuarioInicial"];
    await escopo.ServiceProvider.GetRequiredService<AutenticacaoService>().GarantirUsuarioInicialAsync(senha);
}



// A clínica é brasileira: as telas enviam datas como "04/12/2026 08:15".
// Sem isso, quem decide como ler essa data é a cultura do sistema operacional do servidor:
// pt-BR na máquina de desenvolvimento, invariante no container (onde vira 12 de abril).
var ptBr = new CultureInfo("pt-BR");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(ptBr),
    SupportedCultures = [ptBr],
    SupportedUICultures = [ptBr]
});

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.MapControllers();

app.MapMcp("/mcp").RequireAuthorization(Esquemas.PoliticaDoMcp);

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

app.UseRouting();

// Primeiro descobre quem é (lê o token), depois decide o que pode fazer.
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
    .WithStaticAssets();

app.Run();