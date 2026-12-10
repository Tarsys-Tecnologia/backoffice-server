# Implementation Plan: Cobrança e gateway de pagamento

**Branch**: `008-cobranca-e-gateway` | **Date**: 2026-12-10 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/008-cobranca-e-gateway/spec.md` (aprovada no G1 em 2026-12-10, Q1–Q9 A)

**Status**: G2 aprovado em 2026-12-10 (Lucas: "G2 aprovado e pode commitar"; plano aprovado como apresentado, com os dois desvios R17 e FR-022 para o Gerente). Nenhum pacote novo. **Uma migração** (Gestao: `AdicionarCobranca`, com seed e SQL de dados).

## Summary

Dá à licença o "quanto custa" e o "foi pago":

- **Preços**: `Plano.PrecoMensal` e catálogo de extras por produto (`PrecoExtra`: por unidade acima do plano em cada limite e por módulo ligado por exceção) (R1). Mensalidade como função pura, a mesma na prévia e na fatura; sem desconto e sem cobrança de "sem limite" (Q3, R2).
- **Ciclo e fatura**: ciclo mensal por licença com dia de vencimento da ativação; a ativação paga gera a primeira fatura na hora (Q4); processo diário gera as seguintes com itens congelados, uma por licença e ciclo (Q9, índice único); sem pró-rata (Q5); suspensa não gera (Q6) (R3, R4, R8).
- **Pagamento**: Mercado Pago, só Pix, pela API de Orders, atrás da porta `IGatewayPagamento`, com implementação falsa nos testes (Q1, Q2, R5, R6). Aviso de entrada anônimo, verificado por assinatura HMAC e confirmado por consulta ao gateway, idempotente (R7); conciliação diária (R8).
- **Inadimplência**: vencida + tolerância → licença `Suspensa` com motivo `Inadimplencia` pelo fluxo e evento que já existem; pagamento reativa sozinho; suspensão do staff não (R9).
- **Staff**: lista e detalhe de faturas, baixa manual, prorrogar, cancelar, isenção, prévia da mensalidade, iniciar a cobrança de licenças anteriores à 008 (R17).
- **Minha empresa**: só o Administrador, escopo novo `backoffice.financeiro`: lista, detalhe e Pix; `GET /api/v1/empresa` ganha o aviso de vencida (Q7, R11). CPF/CNPJ exigido na ativação paga (Q8, R12).

Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001–007 (EF Core + Npgsql, OpenIddict 7.10.0, FluentValidation, Scalar.AspNetCore). Mercado Pago por `HttpClient` tipado, **sem SDK**. **Nenhum pacote novo.**

**Storage**: PostgreSQL. Migração `AdicionarCobranca` no `GestaoDbContext` ([data-model.md](data-model.md)): cinco tabelas, sete colunas (seis nulas ou com default), seed de quatro parâmetros e SQL de dados.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit) + `FakeTimeProvider` (já no projeto). `GatewayPagamentoFalso` (novo, em memória, gera avisos assinados), `ReceptorWebhookFalso` (eventos), `OperacoesOpenApi` (contrato), cenários da 005 (Administrador, Gerente) e da 007 (planos). Unitários do adaptador real com `HttpMessageHandler` falso. **Nenhum teste chama a internet.**

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013); o aviso do Mercado Pago precisa da URL pública da API.

**Project Type**: web-service.

**Performance Goals**: o processo diário trata centenas de licenças por ciclo em lotes; o aviso responde em < 1 s além da consulta ao gateway.

**Constraints**:
- Nunca duas faturas por licença e ciclo (SC-002); nenhum aviso sem assinatura válida muda uma fatura (SC-003).
- Nenhuma licença existente começa a ser cobrada no deploy (R17).
- `configuracao.v1` e os eventos sem mudança.
- Token e segredo do gateway só em variável de ambiente; nunca em log, arquivo versionado ou banco.

**Scale/Scope**: dezenas a centenas de licenças pagas; dezenas de faturas por dia.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: preço e extras são catálogo; condição de um cliente = isenção (dado auditado) ou plano próprio; nenhum preço no código.
- [x] **Art. II** Isolamento: rotas da Minha empresa tiram a empresa do token; fatura de outra empresa → 404 (teste com duas empresas); o aviso só acha fatura pela cobrança gravada.
- [x] **Art. III** Módulos: tudo na Gestao; a Identidade só autoriza o Administrador (política nova) e lê o aviso de vencida pela `IGestaoConsulta`. FKs dentro do `gestao`.
- [x] **Art. IV** Configuração: quatro parâmetros `cobranca.*` (Sistema e Empresa, só staff); credenciais por ambiente; `Cobranca:Ativa` liga o worker sem deploy de código.
- [x] **Art. V** Controllers finos + CQRS: um command ou query por rota e por etapa do processo diário; regras em `Fatura`, `Licenca` e funções puras.
- [x] **Art. VI** Test-first: domínio e funções puras em unitário; rotas, processo diário, aviso, concorrência, migração e "Pronto quando" em integração, antes do código, com o vermelho registrado.
- [x] **Art. VII** Contratos:
  - novos: [cobranca-api](contracts/cobranca-api.openapi.yaml) (conferido contra o OpenAPI gerado) e [aviso-mercadopago](contracts/aviso-mercadopago.md) (entrada);
  - `docs/contratos/erros.md`: `GATEWAY_INDISPONIVEL`;
  - `token.md`: escopo `backoffice.financeiro`;
  - `configuracao.v1` e eventos: sem mudança (produtos não precisam de aviso);
  - fluxos do front: `18`, `19`, `20` novos; `00`, `09`, `12`, `16` e `README` ajustados.
- [x] **Art. VIII** Migração aditiva: colunas nulas ou com default, tabelas novas, seed e SQL de dados que só preenche o motivo das suspensas; teste sobe, confere, desce e sobe.
- [x] **Art. IX** Sem pacote novo (sem SDK do Mercado Pago).
- [x] **Art. X** Observabilidade: log estruturado em cada etapa do processo diário (quantas faturas, vencidas, suspensões, conciliações), no aviso (válido, inválido, repetido, divergente) e nas falhas do gateway, sempre com `correlationId` e sem segredo; auditoria de tudo.
- [x] **Art. XI** Segurança: sem dado de cartão; aviso anônimo autenticado por HMAC em tempo constante, janela contra replay e consulta ao gateway antes da baixa; limite por IP na rota do aviso; financeiro só para o Administrador; documento do pagador só para o gateway.
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação:
- `Licenca`: colunas de ciclo, isenção e motivo da suspensão; `Aplicar(Suspender)` pelo staff grava `Staff`; reativar limpa.
- `Plano`: `PrecoMensal`.
- Handlers da 002/007 que ativam licença (`RegistrarLicenca` com `Ativa`, ação `ativar`) passam a conferir o documento e gerar a primeira fatura quando a mensalidade > 0.
- `Error.Codigos` ganha `GatewayIndisponivel` (503 no `Problemas`).
- OpenIddict: escopo `backoffice.financeiro`; política `MinhaEmpresaFinanceiro`.
- `IGestaoConsulta` ganha a leitura do aviso de cobrança por produto (FR-022).
- Worker novo `CobrancaWorker`; `BackofficeFactory` troca o gateway pelo falso e desliga o worker (os testes despacham os commands).

## Project Structure

### Documentation (this feature)

```text
specs/008-cobranca-e-gateway/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/cobranca-api.openapi.yaml · contracts/aviso-mercadopago.md
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Domain/Gestao/Cobranca/{PrecoExtra,Mensalidade,Ciclos,Inadimplencia}.cs   # catálogo e funções puras (R1–R3)
src/Tarsys.Backoffice.Domain/Gestao/Cobranca/Fatura.cs                                           # agregado: itens, cobranças, pagamentos (R4)
src/Tarsys.Backoffice.Domain/Gestao/Licencas/Licenca.cs                                          # ciclo, isenção, motivo da suspensão
src/Tarsys.Backoffice.Domain/Gestao/Planos/Plano.cs                                              # PrecoMensal
src/Tarsys.Backoffice.Domain/Abstractions/Error.cs                                               # GATEWAY_INDISPONIVEL
src/Tarsys.Backoffice.Application/Gestao/Cobranca/{Portas,IGatewayPagamento}.cs                  # repositório, consultas, gateway (R5)
src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/{Precos,Faturas,ProcessoDiario,Pagamentos,MinhasFaturas}.cs
src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/Licencas.cs                           # documento e primeira fatura na ativação
src/Tarsys.Backoffice.Infrastructure/Pagamentos/{GatewayMercadoPago,AvisoMercadoPago,MercadoPagoOpcoes}.cs
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/{Cobranca.cs,ConsultasCobranca.cs,Configurations/CobrancaConfiguration.cs,Migrations/...}
src/Tarsys.Backoffice.Api/Controllers/Gestao/{StaffCobrancaController,StaffFaturasController}.cs
src/Tarsys.Backoffice.Api/Controllers/Cobranca/MinhaEmpresaFaturasController.cs
src/Tarsys.Backoffice.Api/Controllers/Integracao/AvisoMercadoPagoController.cs
src/Tarsys.Backoffice.Api/Workers/CobrancaWorker.cs
src/Tarsys.Backoffice.Api/Seguranca/{MinhaEmpresa.cs,Oidc/ServidorOidc.cs}                         # escopo e política
tests/... UnitTests/Domain/Gestao/{MensalidadeTests,CiclosTests,FaturaTests,LicencaCobrancaTests}.cs
          UnitTests/Infrastructure/{AvisoMercadoPagoTests,GatewayMercadoPagoTests}.cs (HttpMessageHandler falso, exemplos gravados)
          IntegrationTests/Cobranca/ (cenário, preços, ativação, processo diário, concorrência, Pix e aviso, inadimplência, staff, Minha empresa, migração, pronto quando)
          IntegrationTests/Infra/GatewayPagamentoFalso.cs
          IntegrationTests/Contratos/ContratoCobrancaTests.cs
docs/front/18, 19, 20 (novos) · 00 · 09 · 12 · 16 · README
docs/contratos/erros.md · token.md · README (aviso de entrada) · docs/processo/homologacao-render.md (variáveis do Mercado Pago, URL do aviso)
docs/padroes/README.md (seção 008: porta de gateway com falso, aviso com HMAC, worker que despacha commands)
```

**Structure Decision**: a da 001–007 (`docs/padroes/README.md`). Pastas novas: `Domain/Gestao/Cobranca/`, `Application/Gestao/Features/Cobranca/`, `Infrastructure/Pagamentos/`, `IntegrationTests/Cobranca/`.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Porta `IGatewayPagamento` com implementação falsa | Testes sem internet e troca de gateway sem mexer no domínio (pedido do Lucas) | Chamar o Mercado Pago direto do handler prenderia os testes à rede e às credenciais |
| Worker com commands por etapa e trava por etapa | Cada etapa tem a própria transação e é segura para repetir; duas instâncias não duplicam | Um job único numa transação grande travaria tabelas e perderia tudo num erro de uma licença |
| Conciliação diária | O aviso pode se perder (API fora, rede) | Confiar só no aviso deixaria fatura paga como vencida e suspenderia um cliente em dia |
| Rota para iniciar a cobrança de licenças antigas (R17) | Não cobrar ninguém por surpresa no deploy | Gerar ciclo para todas as ativas na migração cobraria o piloto sem combinar |

## Riscos

- **API do Mercado Pago diferente do que o NexusBot usou**: o adaptador é o único ponto; os campos marcados [Builder: conferir] são revistos na documentação antes do T0xx do adaptador; testes do adaptador com exemplos gravados.
- **Fuso e datas** (vencimento, tolerância, dia 29–31): funções puras com unitários de borda; o processo usa o fuso de cada empresa.
- **Aviso público**: abuso e replay mitigados por HMAC, janela de 10 min, consulta ao gateway e limite por IP; sem o segredo configurado, tudo é recusado.
- **Suspensão indevida** por atraso de confirmação: tolerância (7 dias), conciliação diária e reativação automática no pagamento reduzem o impacto; o staff pode prorrogar.
- **Worker ligado sem querer**: `Cobranca:Ativa=false` por padrão; a homologação só cobra quando o Lucas ligar.
- **Mudança de assinatura da ativação** (002/007): handlers da licença ganham dependências (preços, documento); testes antigos que ativam licença sem preço continuam passando (mensalidade zero não gera fatura nem exige documento).
- **Escopo novo no `conta-web`**: o front da Minha empresa precisa pedir `backoffice.financeiro`; sem ele, só perde as faturas (403), o resto continua.

## O que depende do Lucas

- Conta no Mercado Pago (CPF ou CNPJ) e conferência das taxas do Pix antes de contratar.
- Credenciais de **teste** para a homologação e de produção depois: `MercadoPago__AccessToken`, `MercadoPago__SegredoAviso`, opcional `MercadoPago__PagadorTeste__Email`.
- Registrar no painel do Mercado Pago a URL pública do aviso (`MercadoPago__UrlAviso`, a API de homologação no Render) com o tópico `order`.
- No Render: `Cobranca__Ativa=true` quando quiser ligar, `Cobranca__UrlFaturas` e `backoffice.financeiro` em `Oidc__Clientes__conta-web__Escopos`.
- Decidir quando iniciar a cobrança das licenças que já existem (R17).

## O que depende do CRM e do Bot

- Nada obrigatório: a suspensão e a reativação chegam pelo `licenca.status` e pelo `ConfiguracaoTenantAlterada` que já tratam (somente leitura em `Suspensa`).
- Opcional (fora da 008): mostrar "pendência financeira" no produto exigiria o motivo da suspensão na configuração (campo novo em `configuracao.v1`, versão menor).

## Desvios da spec aprovados no G2

- **R17 (rota nova)**: `POST /api/v1/licencas/{id}/cobranca/iniciar` para licenças `Ativa` anteriores à 008 — a spec não previa; sem ela, essas licenças nunca seriam cobradas, ou seriam cobradas no deploy.
- **FR-022 também para o Gerente** (só o aviso, sem valores): a spec não dizia o cargo.

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Na implementação, antes do adaptador: conferir os campos [Builder] na documentação oficial do Mercado Pago (sem chamar a API).
3. Na homologação: o quickstart manual, com as credenciais de teste do Lucas.
