# 🦷 OdontoPrime

Sistema de gestão para clínica odontológica em **.NET 10**. Tem uma agenda com regras de verdade (jornada, bloqueios, encaixe e conflito de horário garantido pelo banco), mensageria confiável com um worker em Java e um **servidor MCP** que deixa assistentes de IA operarem a agenda com as mesmas regras e permissões da recepção.

[![Testes](https://github.com/NICHOLAST0RRES/OdontoPrime/actions/workflows/testes.yml/badge.svg)](https://github.com/NICHOLAST0RRES/OdontoPrime/actions/workflows/testes.yml)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat&logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?style=flat&logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-7.x-FF6600?style=flat&logo=rabbitmq&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-2026--07--28-000000?style=flat)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?style=flat&logo=docker&logoColor=white)
![Testes](https://img.shields.io/badge/testes-160-5E1F87?style=flat)

---

## 📋 Índice

- [Destaques técnicos](#-destaques-técnicos)
- [Rodar em um minuto](#-rodar-em-um-minuto)
- [Visão geral](#-visão-geral)
- [Funcionalidades](#-funcionalidades)
- [Arquitetura](#-arquitetura)
- [Agenda e concorrência](#-agenda-e-concorrência)
- [Mensageria confiável](#-mensageria-confiável)
- [Servidor MCP e segurança](#-servidor-mcp-e-segurança)
- [Lembretes, fuso e tempo](#-lembretes-fuso-e-tempo)
- [Modelo de domínio](#-modelo-de-domínio)
- [Decisões técnicas](#-decisões-técnicas)
- [Testes e CI](#-testes-e-ci)
- [Desenvolvimento local](#-desenvolvimento-local)
- [API REST](#-api-rest)
- [Roadmap](#-roadmap)

---

## ⭐ Destaques técnicos

- **Conflito de agenda impossível, garantido pelo banco.** Uma *exclusion constraint* do PostgreSQL impede duas consultas sobrepostas do mesmo dentista. Um teste de concorrência determinístico, com 10 gravações simultâneas, expôs um *deadlock* real, resolvido com *advisory lock* por dentista. [Detalhes](#-agenda-e-concorrência)
- **Nenhum evento perdido nem duplicado.** Transactional Outbox no .NET e consumidor idempotente (Inbox, retry e DLQ) no worker Java. [Detalhes](#-mensageria-confiável)
- **IA com as mesmas regras da recepção.** Um servidor MCP expõe 7 ferramentas da agenda. O escopo do paciente vem do token JWT, nunca de um parâmetro que o modelo preenche. [Detalhes](#-servidor-mcp-e-segurança)
- **Segurança em todas as portas.** JWT na API e no MCP. As telas usam cookie, com o token guardado no servidor (padrão BFF), e o navegador nunca vê o token.
- **Tempo sob controle.** Tudo passa por `TimeProvider`, inclusive a validade dos tokens. Os testes viajam no tempo sem esperar o relógio real.
- **160 testes no CI**, sendo 84 de integração com PostgreSQL e RabbitMQ reais (Testcontainers). O sistema inteiro sobe com `docker compose`, já com uma clínica de exemplo.

---

## 🚀 Rodar em um minuto

Precisa só do **Docker** com o Compose v2. Não é preciso instalar .NET, Java nem banco.

```bash
git clone https://github.com/NICHOLAST0RRES/OdontoPrime.git
cd OdontoPrime
docker compose up --build -d
```

Abra **http://localhost:8080** e entre com o usuário **`recepcao`** e a senha **`odontoprime`**.

A API aplica as migrations ao subir e, com o banco vazio, cria uma **clínica de exemplo**:

| Dado de exemplo | O que vem |
|---|---|
| Convênios | Particular, Unimed Odonto e Amil Dental |
| Dentistas | 3, com jornadas diferentes (manhã, tarde e dia inteiro) e uma tarde bloqueada por congresso |
| Pacientes | 30, com CPFs fictícios válidos |
| Consultas | Duas semanas de histórico (realizadas, faltas e cancelamentos), a agenda das próximas duas semanas, um encaixe e, em dia útil, consultas de hoje aguardando registro |

As datas partem do momento em que o sistema sobe, então a agenda de exemplo está sempre atual. Os dados de exemplo não geram eventos: pra ver o worker em ação, marque uma consulta pela tela e acompanhe com `docker compose logs -f worker`.

| Serviço | Imagem | Acesso pela máquina |
|---|---|---|
| `api` | Construída deste repositório (`Dockerfile`) | http://localhost:8080 (telas), `/swagger` (API) e `/mcp` (servidor MCP) |
| `worker` | [`ghcr.io/nicholast0rres/ms-notificacao-clinica:1.0.0`](https://github.com/NICHOLAST0RRES/ms-notificacao-clinica) | Só consome eventos |
| `postgres` | `postgres:17`, com os bancos `ProjetoClinica` (API) e `notificacao` (worker) | `localhost:5433`, usuário `postgres`, senha `odontoprime` |
| `rabbitmq` | `rabbitmq:3-management` | http://localhost:15673, usuário `admin`, senha `admin` |

| Comando | Efeito |
|---|---|
| `docker compose ps` | Estado dos serviços (`postgres` e `rabbitmq` devem estar `healthy`) |
| `docker compose logs api` | Logs da API |
| `docker compose down` | Para tudo e **mantém** os dados (volume `odontoprime-dados`) |
| `docker compose down -v` | Para tudo e **apaga** o banco. Na próxima subida, a clínica de exemplo é recriada |

Detalhes da configuração:
- As portas do Postgres e do painel do RabbitMQ fogem do padrão (5432 e 15672) pra não conflitar com instalações locais.
- A API usa a mesma porta dentro e fora do container, porque as telas chamam a API pelo endereço da própria requisição.
- Nenhuma configuração fica dentro das imagens: senhas e chave do JWT entram por variável de ambiente (`POSTGRES_SENHA`, `RABBIT_USUARIO`, `RABBIT_SENHA`, `SENHA_RECEPCAO` e `CHAVE_JWT`), com valores padrão só pra demonstração.
- A versão do worker é fixa no `docker-compose.yml`: cada versão do OdontoPrime sobe com a versão do worker com que foi testada.

---

## 🔭 Visão geral

```
      Recepção (navegador)                 Claude Desktop / agente de IA
              │ cookie                                 │ JWT
              ▼                                        ▼
┌──────────────────────────── OdontoPrime (.NET 10) ────────────────────────────┐
│                                                                               │
│   Razor Pages ──JWT──> API REST              Servidor MCP (/mcp)              │
│                           │                          │                        │
│                           └────────────┬─────────────┘                        │
│                                        ▼                                      │
│                   ConsultaService · AgendaService · BloqueioService           │
│                                        │                                      │
│                                        ▼  mesma transação                     │
│                ┌──────────────────────────────────────────────┐               │
│                │ PostgreSQL                                   │               │
│                │  Consultas (exclusion constraint) + Outbox   │               │
│                └───────────────────────┬──────────────────────┘               │
│                                        │                                      │
│   LembreteScheduler ──(grava na outbox)┤                                      │
│                                        │                                      │
│                         RelayDaOutbox (BackgroundService)                     │
└────────────────────────────────────────┼──────────────────────────────────────┘
                                         │ publisher confirms
                                         ▼
                      RabbitMQ — exchange topic "clinica.eventos"
                                         │
                                         ▼
                   ms-notificacao-clinica (Java 17 / Spring Boot 4)
                   consumidor idempotente (Inbox) + retry + DLQ
```

A tela, a API e o servidor MCP são **três portas de entrada para os mesmos casos de uso**. Nenhuma delas tem regra de negócio própria.

O contrato das mensagens fica no projeto **`Clinica.Contratos`**, uma class library separada, pra que produtor e consumidor compartilhem o mesmo formato sem que o worker dependa da API inteira.

---

## ✨ Funcionalidades

### Agenda
- **Duração por tipo de atendimento:** Avaliação (30 min), Limpeza (45), Restauração (60), Canal (90) e Urgência (30). A recepção pode ajustar, em passos de 15 minutos, até o máximo do tipo.
- **Jornada semanal por dentista**, com vários períodos por dia (por exemplo, 08h–12h e 13h–18h).
- **Bloqueios** de agenda (férias, congresso), que tiram o período dos horários livres.
- **Horários livres** calculados a partir da jornada, dos bloqueios e das consultas: grade de 15 minutos, antecedência mínima de 2h e busca de até 31 dias.
- **Encaixe** fora da jornada, só com motivo informado pela recepção.
- **Conflito impossível:** duas consultas do mesmo dentista nunca se sobrepõem, nem com requisições simultâneas.

### Consultas
- Agendar e **reagendar**, sempre pra um horário futuro, e **cancelar** (só antes do início).
- Registrar **realizada** ou **falta** (só depois do início).
- Seção **"Aguardando registro"**: consultas que já começaram e ainda não têm desfecho.

### Pacientes e profissionais
- Pacientes com **CPF validado** (dígitos verificadores) e convênio.
- **Dentistas** (CRO obrigatório) e **atendentes** (sem CRO).
- Desativação (*soft delete*) e reativação.

### Notificações
- Agendar, reagendar e cancelar geram **eventos de domínio** no RabbitMQ.
- **Lembrete automático** na véspera, às 18h no horário da clínica.
- Entrega **pelo menos uma vez**, mesmo com o RabbitMQ fora do ar no momento da operação.

### IA (servidor MCP)
- Um assistente de IA consulta horários, pacientes e consultas, e marca, remarca ou cancela, com as permissões de quem está usando. [Detalhes](#-servidor-mcp-e-segurança)

### Segurança
- Login da recepção nas telas, JWT na API e no MCP, e perfis de **funcionário** e **paciente**.

### Transversal
- Auditoria automática (`CriadoEm` / `AtualizadoEm`) e *soft delete* global.
- Cultura **pt-BR fixa**: as datas digitadas na tela significam o mesmo em qualquer servidor.
- Swagger UI e uma clínica de exemplo gerada pelo próprio domínio.

---

## 🏗 Arquitetura

A solução segue Clean Architecture: as dependências apontam para dentro, e o domínio não conhece banco, HTTP nem mensageria.

| Projeto | Papel | Depende de |
|---|---|---|
| `OdontoPrime.Domain` | Entidades e regras puras: `Consulta`, `Intervalo`, `PeriodoDeTrabalho`, `RegraDaAgenda`, `CalculadoraDeHorariosLivres`, `Cpf` | Nada |
| `OdontoPrime.Application` | Casos de uso (`ConsultaService`, `AgendaService`, `BloqueioService`), portas (`IClinicaDbContext`, `IOutbox`), `RelogioDaClinica`, `PoliticaDeLembrete` e `Result` | Domain, Contratos |
| `OdontoPrime.Infrastructure` | EF Core e PostgreSQL (`AppDbContext`, configurações e migrations), interceptors, outbox e RabbitMQ, jobs e o gerador de dados de exemplo | Application |
| `OdontoPrime` (web) | API REST, Razor Pages, servidor MCP e autenticação | Application, Infrastructure |
| `Clinica.Contratos` | Records dos eventos, compartilhados com o worker Java | Nada |
| `OdontoPrime.Tests` | Testes de unidade e de integração | Todos |

```
OdontoPrime/                     # projeto web
├── Api/                         # Controllers e DTOs da API REST
├── APIsClient/                  # Clientes HTTP que as telas usam pra falar com a API
├── Autenticacao/                # JWT, login, perfis e quem está chamando (UsuarioDaRequisicao)
├── Mcp/                         # Ferramentas MCP e tradução de erros pro modelo
├── Pages/                       # Razor Pages (interface da recepção)
├── Mappings/                    # Profiles do AutoMapper
├── Validation/                  # Atributo [Cpf] dos formulários
└── local/docker-compose.yml     # RabbitMQ pra desenvolvimento local
```

### Três portas de entrada, um caminho

```
Tela        → ApiClient (JWT do cookie) → Controller          ─┐
Cliente MCP → /mcp (JWT)                → FerramentasDe*       ─┼─→ Services → AppDbContext → PostgreSQL
Jobs        → LembreteScheduler                               ─┘
```

As telas **não acessam o banco**. Elas consomem a própria API por `HttpClient`, e um `DelegatingHandler` coloca o token da recepção logada em cada chamada.

---

## 📅 Agenda e concorrência

### Horários livres
A `CalculadoraDeHorariosLivres` é uma função **pura** do domínio: jornada do dia, menos bloqueios, menos consultas marcadas, dá os trechos livres. Ela devolve os inícios possíveis numa grade de 15 minutos, respeitando a duração do atendimento e a antecedência mínima. O `AgendaService` carrega tudo com **4 consultas ao banco, independente do número de dias e dentistas**, sem o problema de N+1.

### Regra na marcação
A `RegraDaAgenda` classifica um horário como **Livre**, **ForaDaJornada** ou **Bloqueado**. Fora da jornada, a consulta só entra como **encaixe**, com motivo. Bloqueado, nunca entra.

### A garantia no banco
Checar "o horário está livre?" no código e depois gravar tem uma janela de corrida: duas recepcionistas podem marcar o mesmo horário ao mesmo tempo. Por isso, a garantia final é do PostgreSQL, com uma **exclusion constraint**:

```sql
EXCLUDE USING gist ("ProfissionalId" WITH =, tstzrange("DataHora", "Fim", '[)') WITH &&)
WHERE ("StatusConsultaId" = 1 AND "Ativo")
```

Duas consultas **agendadas** do mesmo dentista com intervalos que se sobrepõem são recusadas pelo banco. O erro `23P01` vira `HorarioOcupadoException`, e a API responde **409 Conflict**.

### O deadlock que o teste encontrou
O `ConcorrenciaDeAgendaTests` dispara **10 gravações simultâneas** no mesmo horário. Um "portão" (`SaveChangesInterceptor`) segura todas até que as 10 tenham passado pela checagem do código. O resultado esperado é 1 sucesso e 9 conflitos.

O teste falhava de vez em quando com **`40P01: deadlock detected`**: duas inserções em andamento esperavam uma pela outra na constraint. Havia uma nova tentativa pra deadlock, mas ela **nunca rodava**, porque o Npgsql embrulha erros transitórios numa camada a mais de exceção. Corrigida a nova tentativa, o deadlock ainda esgotava as tentativas na máquina mais lenta do CI.

A solução definitiva foi impedir o deadlock de nascer: o `TravaDaAgendaInterceptor` pega um **`pg_advisory_xact_lock` por dentista** no início da transação. Gravações da mesma agenda viram uma fila, a segunda vê a primeira já confirmada e recebe o conflito na hora. A constraint e a nova tentativa continuam como garantias de reserva.

---

## 📨 Mensageria confiável

O problema clássico: salvar a consulta no banco e publicar o evento no RabbitMQ são duas operações em sistemas diferentes. Se o broker cair entre uma e outra, o evento se perde, ou é publicado pra uma consulta que nunca foi salva.

### Transactional Outbox (lado .NET)

1. O `ConsultaService` grava a consulta **e** o evento (tabela `OutboxMensagens`) na **mesma transação**. Ou os dois existem, ou nenhum.
2. O `RelayDaOutbox` (`BackgroundService`, ciclo de 2s) lê lotes de mensagens pendentes com **`FOR UPDATE SKIP LOCKED`**, o que permite mais de uma instância rodando sem publicar a mesma mensagem duas vezes ao mesmo tempo.
3. A publicação usa **publisher confirms** e **`mandatory: true`**: só marca `PublicadoEm` quando o broker confirma, e uma mensagem sem fila de destino volta como erro em vez de sumir.
4. Na primeira falha, o lote **para**, preservando a ordem dos eventos. A mensagem registra `Tentativas` e `UltimoErro` e é tentada de novo no próximo ciclo.
5. Se o RabbitMQ estiver fora, a aplicação continua aceitando agendamentos normalmente.
6. O `ManutencaoDaOutbox` (a cada 5 min) apaga mensagens publicadas há mais de **7 dias** e avisa no log se a pendente mais antiga está esperando há mais de 5 minutos.

### Eventos publicados

Exchange **`clinica.eventos`** (tipo *topic*, durável). Cada mensagem leva `MessageId` e `Type` nas propriedades AMQP.

| Evento (`Clinica.Contratos`) | Routing key |
|---|---|
| `ConsultaAgendada` | `consulta.agendada` |
| `ConsultaReagendada` | `consulta.reagendada` |
| `ConsultaCancelada` | `consulta.cancelada` |
| `LembreteDeConsulta` | `lembrete.gerado` |

Todos os eventos usam `DateTimeOffset` (com o offset da clínica) e carregam o campo **`OcorridoEm`**, usado pelo consumidor pra descartar eventos que chegam fora de ordem.

### Consumidor idempotente (lado Java)

Como a outbox garante entrega *pelo menos uma vez*, duplicatas são esperadas. O [ms-notificacao-clinica](https://github.com/NICHOLAST0RRES/ms-notificacao-clinica) implementa o padrão **Inbox**: registra cada `MessageId` processado (`mensagens_processadas`) e o último evento aplicado por consulta (`ultimo_evento_por_consulta`), ignorando duplicatas e eventos mais antigos que o já processado. Falhas passam por retry e terminam em **DLX/DLQ**. A imagem do worker é publicada no GHCR pelo CI do repositório dele, só depois dos testes passarem.

---

## 🤖 Servidor MCP e segurança

O [Model Context Protocol](https://modelcontextprotocol.io) é o padrão aberto pra um assistente de IA usar ferramentas de um sistema. Aqui, a clínica é um servidor MCP em `/mcp`, feito com o SDK oficial em C# (2.4), na revisão **2026-07-28** da especificação, que é **sem estado**: cada requisição carrega o próprio token.

### Autenticação por porta

| Porta | Mecanismo | Quem usa |
|---|---|---|
| Telas | Cookie `HttpOnly` com o JWT guardado dentro (padrão BFF) | Recepção |
| API REST | JWT Bearer, perfil `funcionario` | Telas, integrações |
| `/mcp` | JWT Bearer, perfil `funcionario` ou `paciente` | Claude Desktop, agente de IA |

| Token | Validade | Como é obtido |
|---|---|---|
| Funcionário | 8h (um turno) | `POST /Autenticacao/login` com usuário e senha (hash pelo `PasswordHasher`) |
| Paciente | 1h, preso a um paciente (`paciente_id`) | `POST /Autenticacao/token-paciente`, emitido por quem já é confiável |

### Ferramentas

| Ferramenta | Funcionário | Paciente | Tipo |
|---|---|---|---|
| `listar_dentistas` | Sim | Sim | Leitura |
| `buscar_horarios_livres` | Sim | Sim | Leitura |
| `buscar_pacientes` | Sim (CPF mascarado) | Não | Leitura |
| `consultas_do_paciente` | Qualquer paciente (informa o Id) | Só as próprias | Leitura |
| `agendar` | Pra qualquer paciente | Só pra si | Escrita |
| `reagendar` | Qualquer consulta | Só as próprias | Escrita |
| `cancelar` | Qualquer consulta | Só as próprias | Destrutiva |

### Regras que protegem o sistema do modelo
- **O escopo vem do token.** Um paciente nunca informa quem ele é. Se o modelo for convencido a pedir a consulta de outra pessoa, a ferramenta recusa.
- **A consulta de outro paciente responde "Consulta não encontrada"**, igual a uma que não existe, sem confirmar que ela existe.
- **Sem encaixe pelo MCP.** Furar a jornada é decisão da recepção, pela tela.
- **As mesmas regras da tela:** as ferramentas chamam os mesmos serviços, então a outbox, a trava por dentista e a constraint continuam valendo.
- **Erros que o modelo entende:** o `TradutorDeErrosDoMcp` transforma erro de entrada numa dica de correção. Uma falha inesperada vira um código de rastreio, e o detalhe fica só no log.
- **Menos dados pro modelo:** horários no fuso da clínica, respostas limitadas (7 dias de busca, 30 horários) e CPF mascarado.

### Conectar o Claude Desktop

1. Obtenha um token de funcionário (com o compose rodando):
```bash
curl -s -X POST http://localhost:8080/Autenticacao/login \
  -H "Content-Type: application/json" \
  -d '{"login":"recepcao","senha":"odontoprime"}'
```
2. No Claude Desktop, em **Settings → Developer → Edit Config**:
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
3. Reinicie o Claude Desktop e peça, por exemplo: *"Quais horários livres a clínica tem amanhã pra uma avaliação?"*

O token vence em 8h. O fluxo OAuth previsto na especificação do MCP, em que o Desktop abre a tela de login sozinho, está no roadmap.

---

## ⏰ Lembretes, fuso e tempo

**Fuso explícito.** Toda conversão de horário passa pelo `RelogioDaClinica`, que encapsula um `TimeProvider` e o fuso configurado (`Clinica:FusoHorario`, padrão `America/Bahia`). No banco tudo é UTC. Na tela, nos contratos e nas ferramentas MCP, o horário é o da clínica. Isso corrigiu um bug real: uma consulta às 22h em Salvador já é "amanhã" em UTC, e o lembrete saía no dia errado.

**`LembrarEm` calculado no agendamento.** A `PoliticaDeLembrete` define o instante do lembrete (véspera, `Clinica:HoraDoLembrete` = 18h) quando a consulta é agendada ou reagendada. O `LembreteScheduler` só busca consultas `Agendada` com `LembrarEm <= agora` e lembrete ainda não enviado. Reagendar recalcula o campo, e cancelar, registrar falta ou registrar realizada apaga.

**Um relógio só.** Nada chama `DateTime.Now`: os serviços, os interceptors de auditoria e até a validade dos tokens JWT usam o `TimeProvider`. Nos testes, ele é trocado por um relógio controlado, e dá pra simular "véspera às 18h" ou "token vencido depois do turno".

**Cultura fixa.** As telas enviam datas no formato brasileiro (`04/12/2026 08:15`). A aplicação fixa a cultura em pt-BR, pra que essa data signifique o mesmo em qualquer servidor. Num container com cultura invariante, ela viraria 12 de abril.

---

## 🧩 Modelo de domínio

```
Convenio (1) ──< (N) Paciente (1) ──< (N) Consulta (N) >── (1) Profissional (1) ──< (N) PeriodoDeTrabalho
                                           │                        │
                                           ├── TipoAtendimento      └──< (N) Bloqueio
                                           └── StatusConsulta
```

| Entidade | Papel |
|---|---|
| **Consulta** | Agregado central: horário (`DataHora` e `Fim`), tipo, status, encaixe com motivo, lembrete (`LembrarEm`), `AgendadaEm` e `CanceladaEm` |
| **Profissional** | Dentista ou atendente, com CRO condicional e **jornada** (`PeriodoDeTrabalho`: dia da semana, início e fim) |
| **Bloqueio** | Período em que um dentista não atende, com motivo |
| **Paciente** | Auditável, com soft delete e CPF validado pelo value object `Cpf` |
| **Intervalo** | Value object de período (`Sobrepoe`, `Contem`, `Subtrair`), base do cálculo de agenda |
| **Usuario** | Funcionário que entra no sistema, com a senha guardada só em hash |
| **OutboxMensagem** | Evento pendente de publicação |
| **TipoAtendimento** | Tabela de referência com duração padrão e máxima |
| **StatusConsulta** | Tabela de referência: `Agendada` = 1, `Realizada` = 2, `Cancelada` = 3, `Faltou` = 4 |
| **TipoProfissional** | Tabela de referência: `Dentista` = 1, `Atendente` = 2 |
| **Convenio** | Tabela de referência |

### Máquina de estados da consulta

```
                     criação (só no futuro) ──> evento ConsultaAgendada
                              │
                              ▼
                       ┌──────────────┐   reagendar (pra um horário futuro):
                       │   Agendada   │   continua Agendada, recalcula LembrarEm,
                       └──────┬───────┘   evento ConsultaReagendada
                              │
          antes do início     │     depois do início
         ┌────────────────────┼────────────────────┐
         ▼                    ▼                    ▼
   ┌───────────┐        ┌───────────┐        ┌───────────┐
   │ Cancelada │        │ Realizada │        │  Faltou   │
   └───────────┘        └───────────┘        └───────────┘
   evento ConsultaCancelada
```

As transições são métodos da `Consulta` (`Cancelar`, `MarcarComoRealizada`, `MarcarFalta`, `Reagendar`), que recebem o "agora" e recusam o que não faz sentido: cancelar uma consulta que já começou, ou registrar falta antes do horário.

---

## 🔍 Decisões técnicas

**Entidades ricas com `private set`.** Toda mudança de estado passa por um método com nome de negócio, que valida a regra antes de aplicar.

**Garantia no banco, não só no código.** A checagem de horário no serviço dá uma mensagem amigável. A exclusion constraint garante a regra mesmo sob concorrência. A *advisory lock* por dentista transforma a disputa numa fila.

**Outbox em vez de publicar direto.** Publicar no RabbitMQ dentro da requisição acopla a disponibilidade da API à do broker e abre espaço pra eventos perdidos ou "fantasmas".

**`FOR UPDATE SKIP LOCKED` em SQL.** O relay usa `FromSql`, porque o EF Core não expressa esse lock em LINQ. É o que permite escalar o relay horizontalmente.

**MCP como mais uma porta, não como outra regra.** As ferramentas só traduzem entre o modelo e os serviços. A regra e a segurança ficam no .NET, nunca no prompt. Qualquer cliente MCP (o Claude Desktop hoje, o agente Java amanhã) reaproveita as mesmas ferramentas.

**Escopo no token.** O que um paciente pode tocar vem do claim `paciente_id`, que o modelo não consegue alterar.

**BFF nas telas.** O navegador guarda só um cookie `HttpOnly`, e o JWT fica do lado do servidor. A API não aceita o cookie, só o JWT, o que fecha a porta pra CSRF.

**`TimeProvider` em vez de `DateTime.Now`.** Testabilidade e correção de fuso no mesmo movimento.

**Contratos em projeto separado.** `Clinica.Contratos` define o formato das mensagens. Renomear um record muda o `Tipo` da mensagem e é tratado como mudança de contrato.

**Tabelas de referência no lugar de enums persistidos.** `StatusConsulta`, `TipoAtendimento` e `TipoProfissional` são tabelas com seed via `HasData`, mantendo integridade referencial. Constantes como `StatusConsulta.AgendadaId` preservam a legibilidade.

**`Guid.CreateVersion7()` como chave.** GUIDs v7 são ordenáveis por tempo e evitam a fragmentação de índice dos GUIDs aleatórios.

**Imagens versionadas.** O worker é publicado no GHCR com versão semântica, e o compose fixa a versão. Configuração e segredos entram por variável de ambiente, nunca dentro da imagem.

**Dados de exemplo pelo domínio.** A clínica de exemplo é criada pelos construtores e métodos das entidades, então passa pelas mesmas regras de um cadastro de verdade.

---

## 🧪 Testes e CI

**160 testes:** 76 de unidade (11 classes) e 84 de integração (21 classes), com xUnit v3 na Microsoft.Testing.Platform. O GitHub Actions roda a suíte inteira em cada push no `main` e em cada pull request.

- **Unidade:** regras puras, sem infraestrutura.
- **Integração:** sobem **PostgreSQL e RabbitMQ reais** com Testcontainers e a aplicação inteira com `WebApplicationFactory`, com relógio controlado. Nada de banco em memória: a exclusion constraint, o `SKIP LOCKED`, as migrations, os publisher confirms, o JWT e o servidor MCP são testados de verdade.

| Área | Classes | O que garante |
|---|---|---|
| Regras da agenda | `IntervaloTests`, `JornadaTests`, `RegraDaAgendaTests`, `CalculadoraDeHorariosLivresTests`, `ConsultaDuracaoTests`, `ConsultaEncaixeTests`, `BloqueioTests` | Sobreposição de períodos, jornada no fuso certo, grade de 15 min, durações e encaixe com motivo |
| Ciclo da consulta | `ConsultaRegistroTests`, `RegistroDeConsultaTests` | Cancelar só antes do início, realizada e falta só depois, auditoria no relógio da aplicação |
| Agenda com banco | `AgendaDoDentistaTests`, `AgendaServiceTests`, `AgendaApiTests`, `SobreposicaoDeAgendaTests`, `ConcorrenciaDeAgendaTests`, `BloqueioServiceTests`, `BloqueioApiTests`, `EncaixeApiTests`, `JornadaApiTests`, `JornadaPersistenciaTests` | Horários livres de ponta a ponta, constraint contra sobreposição e 10 gravações simultâneas resultando em uma consulta só |
| Mensageria e lembretes | `OutboxTests`, `ManutencaoDaOutboxTests`, `LembreteTests`, `PoliticaDeLembreteTests`, `ContratoDosEventosTests` | Consulta e evento na mesma transação, ordem preservada, lembrete único e contrato JSON estável |
| Segurança | `AutenticacaoTests`, `TelasTests` | Rota sem token recusada, token forjado e token vencido recusados, e telas exigindo login |
| Servidor MCP | `ServidorMcpTests`, `FerramentasDeConsultaTests`, `FerramentasDeEscritaTests`, `ErrosDoMcpTests`, `TradutorDeErrosDoMcpTests` | Paciente não vê nem mexe na consulta de outro, horários no fuso da clínica e erros legíveis pro modelo |
| Dados de exemplo | `GeradorDeDadosDeExemploTests` | Clínica gerada sem duplicar, dentro das regras e sem eventos |

```bash
# na raiz do repositório, com o Docker rodando
dotnet test
```

---

## 🛠 Desenvolvimento local

Pra mexer no código, rodando a API pelo Rider, pelo Visual Studio ou pelo `dotnet run`.

**Pré-requisitos:** [.NET SDK 10](https://dotnet.microsoft.com/download), Docker e a ferramenta `dotnet-ef`:

```bash
dotnet tool install --global dotnet-ef
```

**1. PostgreSQL e RabbitMQ**
```bash
docker run --name clinica-postgres -e POSTGRES_PASSWORD=1212 -e POSTGRES_DB=ProjetoClinica -p 5432:5432 -d postgres:17
docker compose -f OdontoPrime/local/docker-compose.yml up -d
```
A senha `1212` é a do `appsettings.json` de desenvolvimento. O painel do RabbitMQ fica em http://localhost:15672 (`admin` / `admin`).

**2. Segredos** (ficam fora do repositório, no `user-secrets` da sua máquina)
```bash
dotnet user-secrets set "Autenticacao:ChaveDeAssinatura" "$(openssl rand -base64 48)" --project OdontoPrime
dotnet user-secrets set "Autenticacao:SenhaDoUsuarioInicial" "sua-senha" --project OdontoPrime
```
Sem a chave de assinatura, a API se recusa a subir. A senha cria o usuário `recepcao` na primeira subida com a tabela de usuários vazia.

**3. Migrations**
```bash
dotnet ef database update --project OdontoPrime.Infrastructure --startup-project OdontoPrime
```

**4. Convênios** (fora do compose, a clínica de exemplo não é gerada)
```bash
docker exec clinica-postgres psql -U postgres -d ProjetoClinica \
  -c 'INSERT INTO "Convenios" ("Nome") VALUES ($$Particular$$), ($$Unimed$$), ($$Amil$$);'
```

**5. Rodar**
```bash
dotnet run --project OdontoPrime
```
Abra http://localhost:5146 e entre com `recepcao` e a senha do passo 2. O Swagger fica em http://localhost:5146/swagger.

Sem o RabbitMQ, a aplicação continua funcionando: os eventos ficam pendentes na outbox e são publicados quando o broker voltar. Pra ver os eventos sendo consumidos, rode também o [ms-notificacao-clinica](https://github.com/NICHOLAST0RRES/ms-notificacao-clinica).

---

## 📡 API REST

Todas as rotas exigem um **token JWT de funcionário**, menos o login. A documentação interativa fica em `/swagger`.

```bash
TOKEN=$(curl -s -X POST http://localhost:8080/Autenticacao/login \
  -H "Content-Type: application/json" \
  -d '{"login":"recepcao","senha":"odontoprime"}' | sed -E 's/.*"token":"([^"]+)".*/\1/')

curl -H "Authorization: Bearer $TOKEN" http://localhost:8080/Paciente
```

<details>
<summary><b>Ver todas as rotas</b></summary>

### Autenticação
| Método | Rota | Descrição |
|---|---|---|
| `POST` | `/Autenticacao/login` | Login da recepção. Devolve o token (aberta) |
| `POST` | `/Autenticacao/token-paciente` | Emite um token de paciente, restrito a ele |

### Agenda e bloqueios
| Método | Rota | Descrição |
|---|---|---|
| `GET` | `/Agenda/horarios-livres?de=&ate=&tipoAtendimentoId=&profissionalId=` | Horários livres (`profissionalId` opcional) |
| `GET` | `/Bloqueio?profissionalId=` | Bloqueios futuros de um dentista |
| `POST` | `/Bloqueio` | Cria um bloqueio |
| `DELETE` | `/Bloqueio/{id}` | Remove um bloqueio |

### Consultas
| Método | Rota | Descrição | Evento |
|---|---|---|---|
| `GET` | `/Consulta` | Lista as consultas | — |
| `GET` | `/Consulta/{id}` | Busca uma consulta | — |
| `POST` | `/Consulta` | Agenda (com `motivoEncaixe` pra marcar fora da jornada) | `consulta.agendada` |
| `PUT` | `/Consulta/{id}/reagendar` | Reagenda | `consulta.reagendada` |
| `POST` | `/Consulta/{id}/cancelar` | Cancela (antes do início) | `consulta.cancelada` |
| `POST` | `/Consulta/{id}/realizar` | Registra como realizada (depois do início) | — |
| `POST` | `/Consulta/{id}/falta` | Registra a falta (depois do início) | — |

### Pacientes
| Método | Rota | Descrição |
|---|---|---|
| `GET` | `/Paciente` | Lista os pacientes ativos |
| `GET` | `/Paciente/{id}` | Busca um paciente |
| `POST` | `/Paciente` | Cadastra |
| `PUT` | `/Paciente/{id}` | Atualiza |
| `DELETE` | `/Paciente/{id}` | Desativa (soft delete) |
| `POST` | `/Paciente/{id}/reativar` | Reativa |

### Profissionais e jornada
| Método | Rota | Descrição |
|---|---|---|
| `GET` | `/Profissional` | Lista os profissionais ativos |
| `GET` | `/Profissional/{id}` | Busca um profissional |
| `POST` | `/Profissional` | Cadastra |
| `PUT` | `/Profissional/{id}` | Atualiza |
| `DELETE` | `/Profissional/{id}` | Desativa |
| `POST` | `/Profissional/{id}/reativar` | Reativa |
| `GET` | `/Profissional/{id}/jornada` | Jornada semanal |
| `PUT` | `/Profissional/{id}/jornada` | Define a jornada semanal |

### Tabelas de apoio
| Método | Rota | Descrição |
|---|---|---|
| `GET` | `/Convenio` | Convênios |
| `GET` | `/TipoAtendimento` | Tipos de atendimento, com duração padrão e máxima |
| `GET` | `/TipoProfissional` | Tipos de profissional |

### Exemplo: agendar
```http
POST /Consulta
Authorization: Bearer <token>
Content-Type: application/json

{
  "pacienteId": "0198f2c1-3a4b-7c5d-8e9f-a0b1c2d3e4f5",
  "profissionalId": "0198f2c1-9d8e-7f6a-5b4c-3d2e1f0a9b8c",
  "dataHora": "2026-12-15T17:30:00Z",
  "tipoAtendimentoId": 2,
  "duracaoMinutos": null,
  "observacao": "Limpeza de rotina"
}
```
A API recebe `dataHora` em UTC: 17:30Z é 14:30 em Salvador. `duracaoMinutos` vazio usa a duração padrão do tipo.

</details>

### Telas da recepção
| Rota | Descrição |
|---|---|
| `/Login` | Login da recepção |
| `/Consultas` | Agenda, com a seção "Aguardando registro" |
| `/Consultas/Create` | Agendamento, com "Ver horários livres" |
| `/Consultas/Reagendar/{id}` | Reagendamento |
| `/Pacientes` | Pacientes (cadastro e edição) |
| `/Profissionais` | Profissionais (cadastro e edição) |
| `/Profissionais/Jornada/{id}` | Jornada semanal do dentista |
| `/Profissionais/Bloqueios/{id}` | Bloqueios do dentista |

---

## 🗺 Roadmap

O projeto segue um plano de evolução por fases, com foco em mostrar práticas de backend e o uso de IA com responsabilidade.

**Fase 1: mensageria confiável** ✅
- [x] Transactional Outbox com relay (`SKIP LOCKED`, publisher confirms, `mandatory`) e manutenção
- [x] Consumidor idempotente com Inbox, retry e DLQ no worker Java
- [x] Correção de fuso com `TimeProvider` e contratos em `DateTimeOffset` com `OcorridoEm`
- [x] Testes nos dois repositórios e CI com GitHub Actions
- [ ] Dados pessoais fora dos logs, limite de tentativas na outbox e teste de caos (derrubar o RabbitMQ no meio de agendamentos)

**Fase 2: agenda de verdade** ✅
- [x] Clean Architecture (Domain, Application, Infrastructure e Web)
- [x] Duração por tipo, jornada, bloqueios, encaixe e horários livres
- [x] Exclusion constraint e advisory lock contra conflito de horário
- [x] Registro de falta e "Aguardando registro"
- [x] Docker Compose com o sistema inteiro, worker publicado no GHCR e clínica de exemplo

**Fase 3: a clínica como servidor MCP** 🚧
- [x] Servidor MCP com 7 ferramentas e escopo pelo token
- [x] Autenticação JWT na API e no MCP, e login nas telas (BFF)
- [x] Erros traduzidos pro modelo, com código de rastreio
- [ ] ADR "MCP como fronteira do domínio" e vídeo de demonstração
- [ ] Fluxo OAuth do MCP (o Claude Desktop faz o login sozinho)

**Próximas fases**
- [ ] **Agente de agendamento** no Telegram, em Java com Spring AI e Amazon Bedrock, usando as ferramentas MCP
- [ ] Revisão da regra de lembrete pra quem agenda depois das 18h da véspera
- [ ] Guardrails e avaliação do agente (acerto e resistência a prompt injection) e OpenTelemetry de ponta a ponta
- [ ] Previsão de faltas com ML: o modelo decide quem precisa de confirmação, e o agente decide como falar
- [ ] Prontuário eletrônico (entidades `Prontuario`, `RegistroEvolucao` e `Remedio` já esboçadas)
- [ ] Deploy na AWS com Terraform

---

## 👤 Autor

Desenvolvido por **Nicholas Torres** · [GitHub @NICHOLAST0RRES](https://github.com/NICHOLAST0RRES)
