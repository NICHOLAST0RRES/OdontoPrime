<div align="center">

<img src="OdontoPrime/wwwroot/img/odontoprime-mark.png" alt="OdontoPrime" width="120">

# OdontoPrime

*Gestão de clínica odontológica com agenda à prova de conflito, mensageria confiável e um servidor MCP pra IA operar a agenda com segurança.*

[![Testes](https://github.com/NICHOLAST0RRES/OdontoPrime/actions/workflows/testes.yml/badge.svg)](https://github.com/NICHOLAST0RRES/OdontoPrime/actions/workflows/testes.yml)
[![Último commit](https://img.shields.io/github/last-commit/NICHOLAST0RRES/OdontoPrime?label=%C3%BAltimo%20commit)](https://github.com/NICHOLAST0RRES/OdontoPrime/commits/main)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-FF6600?logo=rabbitmq&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-2026--07--28-black)
![Docker Compose](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)

[Visão geral](#visão-geral) • [Decisões](#decisões-de-arquitetura) • [Começar](#começar) • [Como funciona](#como-funciona) • [Servidor MCP](#servidor-mcp) • [Testes](#testes) • [Roadmap](#roadmap)

</div>

O OdontoPrime é o sistema de uma clínica odontológica fictícia, feito como projeto de portfólio de backend. Por fora, é o que uma recepção usa todo dia: pacientes, dentistas, agenda e consultas. Por dentro, cada parte resolve um problema real de sistemas em produção: duas recepcionistas marcando o mesmo horário ao mesmo tempo, um evento que não pode se perder quando o broker cai, um fuso horário que muda o dia do lembrete e um assistente de IA que precisa seguir as mesmas regras e permissões de um funcionário.

> [!TIP]
> Quer ver funcionando? Com o Docker instalado, rode `docker compose up --build -d`, abra http://localhost:8080 e entre com `recepcao` / `odontoprime`. A clínica já vem com dentistas, pacientes e agenda de exemplo.

## Visão geral

```
     Recepção (navegador)               Claude Desktop / agente de IA
             │ cookie                               │ JWT
             ▼                                      ▼
┌─────────────────────────── OdontoPrime (.NET 10) ──────────────────────────┐
│   Razor Pages ──JWT──> API REST            Servidor MCP (/mcp)             │
│                           └───────────┬──────────────┘                     │
│                                       ▼                                    │
│                 ConsultaService · AgendaService · BloqueioService          │
│                                       │ mesma transação                    │
│                                       ▼                                    │
│           PostgreSQL: Consultas (exclusion constraint) + OutboxMensagens   │
│                                       │                                    │
│                        RelayDaOutbox (BackgroundService)                   │
└───────────────────────────────────────┼────────────────────────────────────┘
                                        │ publisher confirms
                                        ▼
                   RabbitMQ (exchange topic "clinica.eventos")
                                 │            ▲
                    eventos de   │            │  respostas do paciente
                    consulta     ▼            │  (confirma, remarca, cancela)
       odontoprime-gestao (Java 17 / Spring Boot 4): Inbox, lembretes e Telegram
```

O caminho também volta: quando o paciente responde ao lembrete pelo Telegram, o Gestão publica a resposta, e o `ConsumidorDeRespostas` do Atendimento aplica na consulta por um [Inbox](#inbox-as-respostas-do-paciente).

A tela, a API REST e o servidor MCP são **três portas de entrada para os mesmos casos de uso**. Nenhuma delas tem regra de negócio própria.

### Stack

<a href="https://skillicons.dev"><img alt="C#, .NET, Java, Spring Boot, PostgreSQL, RabbitMQ, Docker e GitHub Actions" src="https://skillicons.dev/icons?i=cs,dotnet,java,spring,postgres,rabbitmq,docker,githubactions"></a>

### Destaques

- **Nenhum evento perdido nem duplicado**: [Transactional Outbox](#transactional-outbox) no .NET e consumidor idempotente no [Gestão](https://github.com/NICHOLAST0RRES/odontoprime-gestao), o sistema em Java.
- **Telas que consomem a própria API** ([padrão API client](#padrão-api-client-telas-que-consomem-a-própria-api)): toda regra de negócio fica atrás dos endpoints, e o front pode virar Angular sem tocar no backend.
- **Conflito de agenda impossível**, garantido por uma *exclusion constraint* do PostgreSQL e por *advisory lock* por dentista. Um teste com 10 gravações simultâneas prova a regra, e foi ele que expôs um *deadlock* real.
- **IA com as regras da recepção**: 7 ferramentas MCP, com o escopo do paciente vindo do token JWT, nunca de um parâmetro que o modelo preenche.
- **Segurança em todas as portas**: JWT na API e no MCP, e login das telas por cookie, com o token guardado no servidor (BFF).
- **Tempo sob controle**: `TimeProvider` em tudo, inclusive na validade dos tokens. Os testes viajam no tempo.
- **Mensagens nos dois sentidos**: o Atendimento publica pela outbox e consome as respostas do paciente por um [Inbox](#inbox-as-respostas-do-paciente) idempotente, com a mudança na consulta e o registro do evento na mesma transação.
- **195 testes no CI**, sendo 103 de integração com PostgreSQL e RabbitMQ reais (Testcontainers).

## Funcionalidades

| Área | O que a recepção faz |
|---|---|
| **Agenda** | Define a jornada semanal de cada dentista, bloqueia períodos (férias, congresso) e vê os horários livres, já com a duração do atendimento e a antecedência mínima de 2h |
| **Consultas** | Agenda, reagenda e cancela. Marca encaixe fora da jornada, com motivo. Registra a consulta como realizada ou como falta, e vê o que está "aguardando registro" |
| **Cadastros** | Pacientes (CPF validado, convênio) e profissionais (dentista com CRO, atendente sem CRO), com desativação e reativação |
| **Notificações** | Cada marcação, remarcação e cancelamento vira um evento, e o paciente recebe o aviso pelo Telegram. O Gestão envia o lembrete na véspera às 18h e outro 2h antes (nunca antes das 7h) |
| **Confirmação** | O paciente responde ao lembrete com um toque: **Confirmo**, **Preciso remarcar** ou **Não vou comparecer**. A agenda mostra o selo "Confirmada" ou "Pede remarcação", e o "não vou" cancela a consulta e libera o horário |
| **IA** | Pelo Claude Desktop, pergunta horários livres, encontra pacientes, marca, remarca e cancela, com as permissões de funcionário |

Os tipos de atendimento têm duração padrão (Avaliação 30 min, Limpeza 45, Restauração 60, Canal 90, Urgência 30), ajustável em passos de 15 minutos até o máximo de cada tipo.

## Decisões de arquitetura

Duas escolhas definem o desenho do OdontoPrime. Cada uma resolve um problema concreto e tem um custo assumido.

### Padrão API client: telas que consomem a própria API

<p align="center">
  <img src="docs/img/padrao-api-client.svg" alt="Comparação entre Razor Pages puro, Angular com API e o modelo híbrido do OdontoPrime" width="900">
</p>

Há duas formas comuns de fazer as telas de um sistema .NET:

- **Razor Pages puro.** O navegador pede `/Consultas`, o servidor busca os dados, monta o HTML com a tabela já preenchida e devolve. O navegador só exibe. É simples, mas front e back são o mesmo programa: a página chama o serviço direto, e nada impede uma tela de ir ao banco e pular uma validação.
- **Angular com API (SPA).** O navegador baixa o app inteiro e, quando precisa de dados, o próprio app chama a API, que devolve só JSON. Quem desenha a tabela é o JavaScript, no computador do usuário. Front e back ficam separados por um contrato HTTP, mas viram dois sistemas: dois deploys, dois domínios, CORS e dois servidores pra manter.

O OdontoPrime fica no meio. As telas continuam em Razor Pages, mas as páginas não conhecem serviço nem banco. Elas dependem de **API clients**: `IConsultaApiService`, implementado pelo `ConsultaApiClient`, e um por recurso em [`OdontoPrime/APIsClient`](OdontoPrime/APIsClient). São clientes HTTP que chamam os mesmos endpoints que qualquer integração de fora usaria. Nenhuma regra de negócio mora neles: convertem o horário da tela pra UTC, fazem a chamada e traduzem a resposta num `ApiResult` que a página entende. Um `422` de horário fora da jornada, por exemplo, vira a oferta de encaixe na tela.

| O que se ganha | Como |
|---|---|
| Regra de negócio num lugar só | Tela e integrações passam pelos mesmos endpoints. Não existe caminho pela lateral que pule uma validação |
| Fronteira de sistemas separados | Front e back só se conhecem pelo contrato HTTP, como numa SPA |
| Sem a infraestrutura de dois sistemas | Tudo roda num processo só: um deploy, um domínio, sem CORS e sem dois servidores |
| Front trocável | Um front em Angular chamaria os mesmos endpoints que as Razor Pages chamam hoje, e o backend nem perceberia a troca |

**O custo:** cada ação da tela faz uma chamada HTTP extra, do servidor pra ele mesmo, com JSON nos dois sentidos. Numa recepção de clínica, alguns milissegundos a mais não aparecem. A autenticação também precisa atravessar a fronteira: o cookie da tela guarda o JWT do lado do servidor, e um `DelegatingHandler` (`RepassarTokenDaTela`) anexa o token em cada chamada. Veja [Autenticação](#autenticação).

### Transactional Outbox

Marcar uma consulta tem duas consequências: a linha no PostgreSQL e o evento no RabbitMQ, que o Gestão usa pra avisar o paciente. São dois sistemas, e nenhuma transação abrange os dois. Fazendo uma coisa depois da outra, sempre sobra uma janela de falha:

| Ordem | Falha no meio | Resultado |
|---|---|---|
| Salva e depois publica | O RabbitMQ está fora, ou a aplicação cai entre os dois passos | Consulta marcada e paciente nunca avisado |
| Publica e depois salva | O banco recusa a gravação (horário ocupado, por exemplo) | Paciente avisado de uma consulta que não existe |

A outbox fecha essa janela: o evento vira uma linha no **mesmo banco e na mesma transação** da consulta, e um processo separado se encarrega de entregá-lo.

<p align="center">
  <img src="docs/img/transactional-outbox.svg" alt="Fluxo do Transactional Outbox no OdontoPrime: ConsultaService, PostgreSQL, RelayDaOutbox, RabbitMQ e Gestão (Java)" width="560">
</p>

1. **Mesma transação.** O `ConsultaService` registra o evento pela porta `IOutbox`, que só inclui uma linha em `OutboxMensagens` no mesmo `DbContext`. Um único `SaveChanges` grava a consulta e o evento: ou os dois existem, ou nenhum.
2. **Identidade desde o nascimento.** O `Id` da mensagem é um GUID v7 gerado junto com o evento e vira o `MessageId` no RabbitMQ. Se a mesma linha for publicada duas vezes, as duas cópias têm o mesmo identificador.
3. **Relay.** O `RelayDaOutbox` acorda a cada 2 segundos e lê até 50 pendentes, em ordem de criação, com `FOR UPDATE SKIP LOCKED`, pra que duas instâncias da API não publiquem a mesma mensagem ao mesmo tempo.
4. **Confirmação do broker.** A publicação usa publisher confirms e `mandatory: true`. `PublicadoEm` só é marcado depois da confirmação, e uma mensagem sem fila de destino volta como erro em vez de sumir.
5. **Ordem e resiliência.** Na primeira falha, o lote para, pra preservar a ordem dos eventos. A mensagem registra `Tentativas` e `UltimoErro` e volta no ciclo seguinte. Com o RabbitMQ fora, a clínica continua marcando consultas, e os eventos esperam na tabela.
6. **Faxina.** O `ManutencaoDaOutbox` roda a cada 5 minutos: apaga as mensagens publicadas há mais de 7 dias e avisa no log se alguma pendente espera há mais de 5 minutos.

**Do outro lado, o consumidor idempotente.** O [odontoprime-gestao](https://github.com/NICHOLAST0RRES/odontoprime-gestao) aplica o padrão **Inbox**: registra cada `MessageId` processado e o último evento aplicado por consulta, e ignora duplicatas e eventos mais antigos que o já aplicado (pelo campo `OcorridoEm`). Falhas passam por retry e terminam numa DLQ.

| Alternativa | Por que não |
|---|---|
| Publicar depois de salvar, com retry | O retry não cobre a aplicação caindo entre salvar e publicar |
| Transação distribuída (2PC) | O RabbitMQ não participa de transação distribuída com o PostgreSQL |
| CDC lendo o log do banco (Debezium) | Resolve o mesmo problema, mas traz mais uma peça de infraestrutura pra operar. Com o volume de uma clínica, o polling a cada 2s basta |

**O custo:** a entrega é *pelo menos uma vez*. Se a aplicação cair depois de publicar e antes de marcar `PublicadoEm`, a mensagem sai de novo no ciclo seguinte. Por isso o consumidor precisa ser idempotente. Além disso, o evento chega com até cerca de 2 segundos de atraso, e a tabela precisa da faxina descrita no passo 6.

| Evento | Routing key | Publica | Consome |
|---|---|---|---|
| `ConsultaAgendada` | `consulta.agendada` | Atendimento (outbox) | Gestão |
| `ConsultaReagendada` | `consulta.reagendada` | Atendimento (outbox) | Gestão |
| `ConsultaCancelada` | `consulta.cancelada` | Atendimento (outbox) | Gestão |
| `PresencaConfirmada` | `presenca.confirmada` | Gestão (registro do Modulith) | Atendimento |
| `RemarcacaoSolicitada` | `remarcacao.solicitada` | Gestão (registro do Modulith) | Atendimento |
| `CancelamentoSolicitado` | `cancelamento.solicitado` | Gestão (registro do Modulith) | Atendimento |

### Inbox: as respostas do paciente

O Atendimento também consome eventos: as respostas do paciente ao lembrete, que o [Gestão](https://github.com/NICHOLAST0RRES/odontoprime-gestao#confirmação-de-presença) publica. O `ConsumidorDeRespostas` (um `BackgroundService` com o `RabbitMQ.Client`) ouve a fila `clinica.atendimento.respostas-do-paciente`, ligada às três routing keys, e o `ProcessadorDeRespostas` aplica cada uma:

1. **Repetido não passa.** O `EventoId` do evento é a chave da tabela `InboxMensagens`. O mesmo evento duas vezes (reenvio do Gestão ou reentrega do RabbitMQ) bate na chave e é descartado.
2. **O Atendimento tem a palavra final.** A resposta só vale se a consulta continua agendada no horário que o lembrete mostrou e ainda não começou. Se a recepção remarcou ou cancelou no meio do caminho, o evento é registrado como `Ignorada` e nada muda.
3. **Tudo na mesma transação.** O registro no Inbox, a mudança na consulta e, no cancelamento, o `ConsultaCancelada` na outbox vão num `SaveChanges` só. O cancelamento passa pelo mesmo `ConsultaService.CancelarAsync` da tela.
4. **Ack depois do commit.** A mensagem só sai da fila depois que o banco confirmou. Falha passageira ganha 3 tentativas; mensagem inválida vai direto pra DLQ do Atendimento (`clinica.atendimento.dlq`), separada da do Gestão.

O cancelamento fecha uma volta completa pelos dois sistemas: o paciente toca em "Sim, cancelar", o Atendimento cancela, o `ConsultaCancelada` volta pro Gestão, que desfaz o lembrete das 2h e avisa o paciente que a consulta foi cancelada.

O Inbox do Gestão e o do Atendimento seguem a mesma ideia com adaptações: o Gestão usa o `MessageId` do cabeçalho (que a outbox do .NET fixa) e confere a ordem pelo `OcorridoEm`; o Atendimento usa o `EventoId` do corpo (o Modulith não fixa um id no cabeçalho) e confere a validade pela própria consulta.

## Começar

### Com Docker (recomendado)

Precisa só do [Docker](https://docs.docker.com/get-docker/) com o Compose v2.

```bash
git clone https://github.com/NICHOLAST0RRES/OdontoPrime.git
cd OdontoPrime
docker compose up --build -d
```

| Serviço | Endereço | Acesso |
|---|---|---|
| Telas da recepção | http://localhost:8080 | `recepcao` / `odontoprime` |
| API REST (Swagger) | http://localhost:8080/swagger | Token JWT (veja [API REST](#api-rest)) |
| Servidor MCP | http://localhost:8080/mcp | Token JWT (veja [Servidor MCP](#servidor-mcp)) |
| Painel do RabbitMQ | http://localhost:15673 | `admin` / `admin` |
| PostgreSQL | `localhost:5433` | `postgres` / `odontoprime` |

Na primeira subida, a API aplica as migrations e cria uma **clínica de exemplo**: 3 convênios, 3 dentistas com jornadas diferentes e uma tarde bloqueada, 30 pacientes, duas semanas de histórico (realizadas, faltas e cancelamentos) e a agenda das próximas duas semanas, com um encaixe e, em dia útil, consultas de hoje aguardando registro. As datas partem do momento em que o sistema sobe, então a agenda está sempre atual.

> [!NOTE]
> Os dados de exemplo não geram eventos. Pra ver uma notificação atravessar o sistema, marque uma consulta pela tela e acompanhe com `docker compose logs -f gestao`.

`docker compose down` para tudo e mantém os dados. `docker compose down -v` apaga o banco, e a clínica de exemplo é recriada na próxima subida.

> [!IMPORTANT]
> Se você subiu o projeto antes de o Gestão substituir o worker de notificações, rode `docker compose down -v` uma vez. O banco `gestao` só é criado com o volume vazio.

### Avisos pelo Telegram

O Gestão envia ao paciente, por um bot do Telegram, a confirmação de marcação, remarcação e cancelamento, e o lembrete da consulta. Sem token, o canal fica desligado e o resto do sistema funciona igual.

1. No Telegram, abra o [@BotFather](https://t.me/BotFather), mande `/newbot` e guarde o token que ele devolve.
2. Crie um arquivo `.env` na raiz do projeto, com o token, e suba o compose de novo:

   ```bash
   echo "TELEGRAM_TOKEN=cole-o-token-aqui" >> .env
   docker compose up -d
   ```

3. Abra o seu bot, mande `/start` e toque em **Compartilhar meu telefone**. Depois, marque pela tela uma consulta pra um paciente com esse telefone: a confirmação chega no Telegram. O lembrete chega com os botões **Confirmo**, **Preciso remarcar** e **Não vou comparecer**, e a resposta aparece na tela de Consultas.

> [!WARNING]
> O token vale como senha do bot. O `.env` já está no `.gitignore`: nunca coloque o token no `docker-compose.yml` nem em outro arquivo versionado.

O bot só aceita o contato do próprio usuário, em conversa privada. Os detalhes da vinculação e do envio estão no [README do Gestão](https://github.com/NICHOLAST0RRES/odontoprime-gestao#canal-telegram).

<details>
<summary><b>Detalhes do ambiente Docker</b></summary>

- O Gestão vem de uma imagem publicada no GHCR, com a versão fixa no `docker-compose.yml` (`1.3.0`): cada versão do OdontoPrime sobe com o Gestão com que foi testada.
- O Postgres e o painel do RabbitMQ usam portas fora do padrão (5433 e 15673) pra não conflitar com instalações locais. A API usa a mesma porta dentro e fora do container, porque as telas chamam a API pelo endereço da própria requisição.
- Nada de configuração fica dentro das imagens. Senhas, chave do JWT e token do bot entram por variável de ambiente (`POSTGRES_SENHA`, `RABBIT_USUARIO`, `RABBIT_SENHA`, `SENHA_RECEPCAO`, `CHAVE_JWT`, `CHAVE_DO_GESTAO` e `TELEGRAM_TOKEN`), no terminal ou num arquivo `.env` na raiz.

</details>

> [!WARNING]
> As senhas e a chave do JWT do compose são valores de demonstração. Troque pelas variáveis de ambiente antes de expor o sistema fora da sua máquina.

### Desenvolvimento local

<details>
<summary><b>Rodar a API pelo Rider, pelo Visual Studio ou pelo <code>dotnet run</code></b></summary>

**Pré-requisitos:** [.NET SDK 10](https://dotnet.microsoft.com/download), Docker e o `dotnet-ef` (`dotnet tool install --global dotnet-ef`).

1. Suba o PostgreSQL e o RabbitMQ:
   ```bash
   docker run --name clinica-postgres -e POSTGRES_PASSWORD=1212 -e POSTGRES_DB=ProjetoClinica -p 5432:5432 -d postgres:17
   docker compose -f OdontoPrime/local/docker-compose.yml up -d
   ```
   A senha `1212` é a do `appsettings.json` de desenvolvimento.

2. Configure os segredos, que ficam no `user-secrets` da sua máquina, fora do repositório:
   ```bash
   dotnet user-secrets set "Autenticacao:ChaveDeAssinatura" "$(openssl rand -base64 48)" --project OdontoPrime
   dotnet user-secrets set "Autenticacao:SenhaDoUsuarioInicial" "sua-senha" --project OdontoPrime
   ```

3. Aplique as migrations:
   ```bash
   dotnet ef database update --project OdontoPrime.Infrastructure --startup-project OdontoPrime
   ```

4. Cadastre os convênios (fora do compose, a clínica de exemplo não é gerada):
   ```bash
   docker exec clinica-postgres psql -U postgres -d ProjetoClinica \
     -c 'INSERT INTO "Convenios" ("Nome") VALUES ($$Particular$$), ($$Unimed$$), ($$Amil$$);'
   ```

5. Rode e entre em http://localhost:5146 com `recepcao` e a senha do passo 2:
   ```bash
   dotnet run --project OdontoPrime
   ```

> [!IMPORTANT]
> Sem a chave de assinatura do passo 2, a API se recusa a subir. É de propósito: a configuração errada aparece na subida, e não no primeiro login. A senha do passo 2 cria o usuário `recepcao` na primeira subida, com a tabela de usuários vazia.

Sem o RabbitMQ a aplicação continua funcionando: os eventos esperam na outbox até o broker voltar. Pra ver as notificações e os lembretes, rode também o [odontoprime-gestao](https://github.com/NICHOLAST0RRES/odontoprime-gestao).

</details>

## Como funciona

### Arquitetura

A solução segue Clean Architecture: as dependências apontam pra dentro, e o domínio não conhece banco, HTTP nem mensageria.

| Projeto | Responsabilidade |
|---|---|
| `OdontoPrime.Domain` | Entidades e regras puras: `Consulta`, `Intervalo`, `PeriodoDeTrabalho`, `RegraDaAgenda`, `CalculadoraDeHorariosLivres`, `Cpf` |
| `OdontoPrime.Application` | Casos de uso (`ConsultaService`, `AgendaService`, `BloqueioService`), portas (`IClinicaDbContext`, `IOutbox`) e `RelogioDaClinica` |
| `OdontoPrime.Infrastructure` | EF Core e PostgreSQL, migrations, interceptors, outbox, inbox e RabbitMQ, jobs e o gerador da clínica de exemplo |
| `OdontoPrime` | API REST, Razor Pages e seus API clients, servidor MCP e autenticação |
| `Clinica.Contratos` | Records dos eventos, nos dois sentidos: os que o Atendimento publica e as respostas que o Gestão publica |
| `OdontoPrime.Tests` | Testes de unidade e de integração |

As telas não acessam serviço nem banco: elas consomem a própria API (veja o [padrão API client](#padrão-api-client-telas-que-consomem-a-própria-api)).

### Agenda e concorrência

Os horários livres saem de uma função pura do domínio, a `CalculadoraDeHorariosLivres`: a jornada do dia, menos os bloqueios, menos as consultas marcadas, numa grade de 15 minutos. O `AgendaService` carrega tudo em 4 consultas ao banco, qualquer que seja o período, sem N+1.

Checar "o horário está livre?" no código e depois gravar deixa uma janela de corrida. Por isso, a garantia final é do PostgreSQL:

```sql
EXCLUDE USING gist ("ProfissionalId" WITH =, tstzrange("DataHora", "Fim", '[)') WITH &&)
WHERE ("StatusConsultaId" = 1 AND "Ativo")
```

Duas consultas agendadas do mesmo dentista com horários sobrepostos são recusadas pelo banco, e a API responde **409 Conflict**.

O teste `ConcorrenciaDeAgendaTests` segura 10 gravações no mesmo horário até que todas passem pela checagem do código e solta todas juntas. Ele falhava de vez em quando com `40P01: deadlock detected`. A nova tentativa que existia **nunca rodava**, porque o Npgsql embrulha erros transitórios numa camada a mais de exceção. Mesmo corrigida, ela não bastava na máquina mais lenta do CI. A solução foi impedir o deadlock de nascer: um `pg_advisory_xact_lock` por dentista no início da transação transforma as gravações da mesma agenda numa fila.

### Tempo e fuso horário

- No banco, tudo é UTC. Na tela, nos eventos e nas ferramentas MCP, o horário é o da clínica (`America/Bahia`), convertido num lugar só, o `RelogioDaClinica`.
- Nada chama `DateTime.Now`: serviços, auditoria e validade dos tokens usam o `TimeProvider`, que os testes trocam por um relógio controlado.
- A cultura da aplicação é fixa em pt-BR. Sem isso, `04/12/2026` digitado na tela virava 12 de abril num container com cultura invariante.

### Ciclo de vida da consulta

```
            criação (no futuro) ──> evento ConsultaAgendada
                     │
                     ▼
              ┌──────────────┐   reagendar: continua Agendada,
              │   Agendada   │   evento ConsultaReagendada (o Gestão recalcula o lembrete)
              └──────┬───────┘
   antes do início   │   depois do início
     ┌───────────────┼───────────────┐
     ▼               ▼               ▼
 Cancelada       Realizada         Faltou
```

As transições são métodos da `Consulta` que recebem o "agora" e recusam o que não faz sentido, como cancelar uma consulta que já começou ou registrar falta antes do horário.

## Servidor MCP

O [Model Context Protocol](https://modelcontextprotocol.io) é o padrão aberto pra um assistente de IA usar as ferramentas de um sistema. O OdontoPrime expõe um servidor MCP em `/mcp`, feito com o [SDK oficial em C#](https://csharp.sdk.modelcontextprotocol.io) na revisão **2026-07-28** da especificação, que é sem estado: cada requisição leva o próprio token.

| Ferramenta | Funcionário | Paciente |
|---|---|---|
| `listar_dentistas` | Sim | Sim |
| `buscar_horarios_livres` | Sim | Sim |
| `buscar_pacientes` | Sim, com CPF mascarado | Não |
| `consultas_do_paciente` | De qualquer paciente | Só as próprias |
| `agendar` | Pra qualquer paciente | Só pra si |
| `reagendar` | Qualquer consulta | Só as próprias |
| `cancelar` | Qualquer consulta | Só as próprias |

As ferramentas chamam os mesmos serviços da tela, então todas as regras da agenda valem também pra IA. Além delas:

- **O escopo vem do token.** Um paciente nunca informa quem ele é. Se o modelo for convencido a pedir a consulta de outra pessoa, a ferramenta recusa, e responde "Consulta não encontrada" sem confirmar que ela existe.
- **Sem encaixe pela IA.** Marcar fora da jornada é decisão da recepção, pela tela.
- **Erros que o modelo entende.** Entrada mal formada vira uma dica de correção, e uma falha inesperada vira um código de rastreio, sem detalhe interno.
- **Menos dados pro modelo.** Horários no fuso da clínica, respostas limitadas (7 dias de busca, 30 horários) e CPF mascarado.

<details>
<summary><b>Conectar o Claude Desktop</b></summary>

1. Obtenha um token de funcionário, com o compose rodando:
   ```bash
   curl -s -X POST http://localhost:8080/Autenticacao/login \
     -H "Content-Type: application/json" \
     -d '{"login":"recepcao","senha":"odontoprime"}'
   ```
2. No Claude Desktop, abra **Settings → Developer → Edit Config** e adicione:
   ```json
   {
     "mcpServers": {
       "odontoprime": {
         "command": "npx",
         "args": ["-y", "mcp-remote", "http://localhost:8080/mcp", "--header", "Authorization:${AUTH_HEADER}"],
         "env": { "AUTH_HEADER": "Bearer COLE_O_TOKEN_AQUI" }
       }
     }
   }
   ```
3. Reinicie o Claude Desktop e pergunte, por exemplo: *"Quais horários livres a clínica tem amanhã pra uma avaliação?"*

O token de funcionário vale 8 horas. Depois disso, gere outro e troque na configuração. O fluxo OAuth do MCP, em que o Desktop faz o login sozinho, está no [roadmap](#roadmap).

</details>

### Autenticação

| Porta | Mecanismo | Quem usa |
|---|---|---|
| Telas | Cookie `HttpOnly`, com o JWT guardado do lado do servidor | Recepção |
| API REST | JWT Bearer, perfil `funcionario` | Telas e integrações |
| `/mcp` | JWT Bearer, perfil `funcionario` ou `paciente` | Claude Desktop e agente de IA |
| `/Autenticacao/token-paciente-por-telefone` | Chave de serviço no cabeçalho `X-Chave-Do-Gestao`, perfil `servico` | Gestão |

O token de funcionário (8h) sai do login. O token de paciente (1h) é emitido por quem já é confiável, em `POST /Autenticacao/token-paciente`, e fica preso àquele paciente.

O Gestão conhece o paciente só pelo telefone vinculado no Telegram. Pra agir em nome dele, manda esse telefone em `POST /Autenticacao/token-paciente-por-telefone` e recebe o mesmo token de 1h. A chave do Gestão não abre nenhuma outra rota, e cada emissão fica no log, sem o telefone. Se o número for de mais de um paciente (mãe e filho, por exemplo), a resposta é 409: na dúvida, nenhum token sai. Sem `CHAVE_DO_GESTAO` configurada, a rota fica fechada. Pra gerar a chave:

```bash
echo "CHAVE_DO_GESTAO=$(openssl rand -hex 32)" >> .env
```

## API REST

Todas as rotas exigem token de funcionário, menos o login e a do token por telefone, que é só do Gestão. A documentação interativa fica em `/swagger`.

```bash
TOKEN=$(curl -s -X POST http://localhost:8080/Autenticacao/login \
  -H "Content-Type: application/json" \
  -d '{"login":"recepcao","senha":"odontoprime"}' | sed -E 's/.*"token":"([^"]+)".*/\1/')

curl -H "Authorization: Bearer $TOKEN" http://localhost:8080/Consulta
```

<details>
<summary><b>Todas as rotas</b></summary>

| Método | Rota | Descrição |
|---|---|---|
| `POST` | `/Autenticacao/login` | Login da recepção (rota aberta) |
| `POST` | `/Autenticacao/token-paciente` | Token restrito a um paciente |
| `POST` | `/Autenticacao/token-paciente-por-telefone` | O mesmo token, a partir do telefone (só o Gestão, com a chave dele) |
| `GET` | `/Agenda/horarios-livres?de=&ate=&tipoAtendimentoId=&profissionalId=` | Horários livres (`profissionalId` é opcional) |
| `GET` `POST` | `/Consulta` | Lista e agenda (`motivoEncaixe` pra marcar fora da jornada) |
| `GET` | `/Consulta/{id}` | Busca uma consulta |
| `PUT` | `/Consulta/{id}/reagendar` | Reagenda |
| `POST` | `/Consulta/{id}/cancelar` | Cancela, antes do início |
| `POST` | `/Consulta/{id}/realizar` | Registra como realizada, depois do início |
| `POST` | `/Consulta/{id}/falta` | Registra a falta, depois do início |
| `GET` `POST` | `/Paciente` | Lista e cadastra |
| `GET` `PUT` `DELETE` | `/Paciente/{id}` | Busca, atualiza e desativa |
| `POST` | `/Paciente/{id}/reativar` | Reativa |
| `GET` `POST` | `/Profissional` | Lista e cadastra |
| `GET` `PUT` `DELETE` | `/Profissional/{id}` | Busca, atualiza e desativa |
| `POST` | `/Profissional/{id}/reativar` | Reativa |
| `GET` `PUT` | `/Profissional/{id}/jornada` | Consulta e define a jornada semanal |
| `GET` `POST` | `/Bloqueio` | Bloqueios futuros de um dentista (`?profissionalId=`) e criação |
| `DELETE` | `/Bloqueio/{id}` | Remove um bloqueio |
| `GET` | `/Convenio`, `/TipoAtendimento`, `/TipoProfissional` | Tabelas de apoio |

A API recebe e devolve datas em UTC. Quem converte pro horário da clínica são as telas e as ferramentas MCP.

</details>

## Testes

**195 testes**: 92 de unidade e 103 de integração, com xUnit v3. O GitHub Actions roda tudo em cada push no `main` e em cada pull request.

Os testes de integração sobem **PostgreSQL e RabbitMQ reais** com Testcontainers e a aplicação inteira com `WebApplicationFactory`, com um relógio controlado. Não há banco em memória: a constraint, o `SKIP LOCKED`, as migrations, os publisher confirms, o JWT e o servidor MCP são exercitados de verdade.

| Área | O que os testes garantem |
|---|---|
| Regras da agenda | Sobreposição de períodos, jornada no fuso certo, grade de 15 minutos, durações e encaixe com motivo |
| Agenda com banco | Horários livres de ponta a ponta, constraint contra sobreposição e 10 gravações simultâneas resultando numa consulta só |
| Ciclo da consulta | Cancelar só antes do início, realizada e falta só depois, auditoria no relógio da aplicação |
| Mensageria | Consulta e evento na mesma transação, ordem preservada e contrato JSON dos eventos estável, nos dois sentidos |
| Respostas do paciente | Confirmação, remarcação e cancelamento aplicados uma vez só, resposta pra um horário que mudou ignorada, mensagem inválida na DLQ e o caminho pelo RabbitMQ de verdade |
| Segurança | Rota sem token recusada, token forjado ou vencido recusado e telas exigindo login |
| Servidor MCP | Paciente sem acesso à consulta de outro, horários no fuso da clínica e erros legíveis pro modelo |
| Dados de exemplo | Clínica gerada uma vez só, dentro das regras e sem eventos |

```bash
# na raiz do repositório, com o Docker rodando
dotnet test
```

## Solução de problemas

| Sintoma | Causa provável e solução |
|---|---|
| A API não sobe e reclama de `ChaveDeAssinatura` | Falta a chave do JWT. No desenvolvimento local, configure o `user-secrets` (passo 2). No compose, ela já tem um valor padrão |
| `docker compose up` falha com a porta 8080, 5433 ou 15673 em uso | Outro processo usa a porta. Pare o processo ou mude o mapeamento no `docker-compose.yml` |
| O login falha depois de trocar a senha no `user-secrets` | O usuário `recepcao` só é criado com a tabela de usuários vazia. Apague o usuário no banco e reinicie a API |
| O Claude Desktop mostra o servidor com erro | O token venceu (8h) ou a API não está no ar. Gere um token novo e reinicie o Desktop |
| `dotnet test` falha nos testes de integração | O Docker precisa estar rodando: os testes sobem PostgreSQL e RabbitMQ em containers |

## Roadmap

O projeto evolui por fases, com foco em práticas de backend e no uso responsável de IA.

- **Fase 1, mensageria confiável**
  - [x] Outbox com relay, consumidor idempotente, correção de fuso, testes e CI nos dois repositórios
  - [ ] Dados pessoais fora dos logs, limite de tentativas na outbox e teste de caos (derrubar o RabbitMQ no meio de agendamentos)
- **Fase 2, agenda de verdade**
  - [x] Clean Architecture, jornada, bloqueios, encaixe, horários livres, constraint contra conflito e registro de falta
  - [x] Docker Compose com o sistema inteiro, Gestão publicado no GHCR e clínica de exemplo
- **Fase 3, a clínica como servidor MCP**
  - [x] 7 ferramentas com escopo pelo token, autenticação JWT, login nas telas e erros traduzidos pro modelo
  - [ ] Fluxo OAuth do MCP (o Claude Desktop faz o login sozinho)
- **Fase 4, relacionamento com o paciente** (no [Gestão](https://github.com/NICHOLAST0RRES/odontoprime-gestao))
  - [x] Spring Modulith, política de lembretes (véspera às 18h ou 2h antes) e avisos pelo Telegram
  - [x] Confirmação de presença pelo Telegram (confirmo, remarcar, não vou), com resposta de volta ao Atendimento por um Inbox
- **Próximas fases**
  - [ ] Agente de agendamento no Telegram, em Java com Spring AI e Amazon Bedrock, usando as ferramentas MCP
  - [ ] Guardrails e avaliação do agente, e rastreamento de ponta a ponta com OpenTelemetry
  - [ ] Previsão de faltas com ML: o modelo decide quem precisa de confirmação, e o agente decide como falar
  - [ ] Prontuário eletrônico e deploy na AWS com Terraform

## Recursos

- [odontoprime-gestao](https://github.com/NICHOLAST0RRES/odontoprime-gestao): o sistema em Java que consome os eventos, envia notificações e lembretes e publica as respostas do paciente
- [Model Context Protocol](https://modelcontextprotocol.io) e o [SDK em C#](https://csharp.sdk.modelcontextprotocol.io)
---

<div align="center">

Feito por **Nicholas Torres** · [GitHub](https://github.com/NICHOLAST0RRES)

</div>
