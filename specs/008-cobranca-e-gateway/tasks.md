# Tasks: Cobrança e gateway de pagamento
  > Começa na US1 (preços, extras, mensalidade) e cresce a cada história (empresa com documento, ativação, processo diário, Pix).

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código vem depois de uma task de teste que precisa FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`). **Nenhum teste chama a internet**: o Mercado Pago é sempre o `GatewayPagamentoFalso` ou um `HttpMessageHandler` falso.

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-10 (Lucas: "G2 aprovado e pode commitar"). Nenhum pacote novo. Uma migração (`AdicionarCobranca`, Gestao, com seed e SQL de dados). Nenhum segredo em arquivo: só nomes de variáveis.

---

## Phase 1: Setup

- [x] T001 [P] `GatewayPagamentoFalso` (implementa `IGatewayPagamento` em memória): cria cobranças com id previsível, permite "pagar" (valor e data), expirar e falhar (indisponível); gera o aviso assinado (`x-signature`, `x-request-id`, query `data.id`) com um segredo de teste; registrado pela `BackofficeFactory` no lugar do real, com `Cobranca:Ativa=false` (worker desligado), em `tests/Tarsys.Backoffice.IntegrationTests/Infra/GatewayPagamentoFalso.cs` — R5
  > Feito: `Provedor` = `MercadoPago`, ids `ORDTST000001…`; `Pagar`, `Expirar`, `Indisponivel`, `Assinar` (segredo de teste); a fábrica liga também `backoffice.financeiro` no `conta-web` e `Cobranca:UrlFaturas`.
- [x] T002 [P] Cenário `CenarioCobranca`: staff (chave), empresa com documento e Administrador (token `conta-web` com `backoffice.financeiro`), Gerente, segunda empresa, plano `BOT_INICIAL` com preço, licença no plano; helpers para pôr preço e extras, ativar a licença, rodar cada command do processo diário com `FakeTimeProvider` avançado, pedir o Pix e mandar o aviso do falso, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/CenarioCobranca.cs` — plan "Testing"

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [x] T003 [P] Unitário: `Mensalidade.Calcular` — plano com e sem preço; excedente da sobrescrita × preço do extra; sobrescrita abaixo do plano (sem desconto); "sem limite" sobre plano com limite → aviso `ExtraIlimitado` sem item (Q3); excedente sem preço → `ExtraSemPreco`; módulo ligado por exceção com e sem preço; exceção que desliga sem desconto; ordem estável dos itens, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/MensalidadeTests.cs` — R2, FR-003
  > Evidência red (T003–T008, antes do código): `dotnet build tests/Tarsys.Backoffice.UnitTests` → CS0234/CS0246: `Domain.Gestao.Cobranca` (8), `Application.Gestao.Cobranca` (2), `Infrastructure.Pagamentos` (4), `GatewayMercadoPago` (4), `PedidoCobranca`, `ItemPrecoExtra`, `Fatura` (2 cada). Depois: 514/514 verdes.
- [x] T004 [P] Unitário: `Ciclos` (próximo vencimento com dia 29–31 em meses curtos e bissexto; data de geração com antecedência; "hoje" no fuso da empresa perto da meia-noite UTC) e `Inadimplencia` (deve suspender em vencimento + tolerância + 1, não no dia; data prevista), em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/CiclosTests.cs` — R3, FR-005, FR-015
- [x] T005 [P] Unitário: `Fatura` — criar com itens (total = Σ, > 0); transições válidas e `CONFLITO` nas finais; prorrogar (data futura, volta a `Aberta`); uma cobrança `Pendente` não expirada por vez; registrar pagamento com valor igual (`Paga`) e diferente (`Conferir`, sem baixa); pagamento repetido pelo mesmo id externo não muda nada, em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/FaturaTests.cs` — R4, FR-007, FR-011
- [x] T006 [P] Unitário: `Licenca` com cobrança — `IniciarCiclo`/`AvancarCiclo`; isenção (motivo, até); suspensão do staff grava `Staff`, `SuspenderPorInadimplencia` grava `Inadimplencia`, reativar limpa; `Plano.DefinirPreco` (≥ 0 ou nulo); `PrecosExtras.Substituir` (item fora do catálogo de limites ou dos módulos do produto, preço negativo, repetido), em `tests/Tarsys.Backoffice.UnitTests/Domain/Gestao/LicencaCobrancaTests.cs` — R1, R3, R9
- [x] T007 [P] Unitário: `AvisoMercadoPago` — manifesto (partes ausentes omitidas, `data.id` alfanumérico em minúsculas), HMAC válido, inválido, `v1` não hexadecimal, `ts` em segundos e milissegundos, fora de ±10 min, segredo vazio → sempre falso, em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/AvisoMercadoPagoTests.cs` — R7
- [x] T008 [P] Unitário: `GatewayMercadoPago` com `HttpMessageHandler` falso — criar Pix monta `POST /v1/orders` com `Authorization: Bearer`, `X-Idempotency-Key` = id da cobrança, `external_reference` = id da fatura, valor com duas casas em texto, `payment_method pix/bank_transfer`, `expiration_time` ISO 8601 preso a [30 min, 30 dias]; lê o código Pix da resposta gravada; consulta (`processed`/`accredited` → paga, valor pago); 5xx e timeout → `GatewayIndisponivel`; 404 na consulta → `null`; token nunca no log, em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/GatewayMercadoPagoTests.cs` e exemplos em `tests/Tarsys.Backoffice.UnitTests/Infrastructure/Exemplos/mercadopago-*.json` — R6
  > Antes: conferir na documentação oficial os campos marcados [Builder] no R6 (sem chamar a API) e anotar aqui a página e a data.
  > Conferido em 2026-12-10 sem chamar a API: guia do plugin oficial do Mercado Pago (`mp-integrate/references/guides/checkout-api.md` e `webhooks.md`, atualizados em 2026-06-22) — `POST /v1/orders` com `type online`, `processing_mode automatic`, `total_amount` em texto, `payer.identification {type, number}`, `X-Idempotency-Key`, manifesto HMAC `id:…;request-id:…;ts:…;`; e a integração do NexusBot em produção — `payment_method.qr_code`, paga = `processed` + `accredited`, `total_paid_amount`. O tópico das Orders aparece como `orders` no guia e `order` no NexusBot: o aviso aceita os dois. `qr_code_base64` é opcional.
- [x] T009 Integração: migração `AdicionarCobranca` num banco à parte — migra até `AdicionarPlanos` com uma licença `Suspensa` e uma `Ativa`, sobe e confere colunas novas, seed das quatro `cobranca.*`, `MotivoSuspensao = Staff` na suspensa e nulo na ativa, nenhuma fatura criada; desce e sobe, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/MigracaoCobrancaTests.cs` — R16, R17
  > O teste é escrito e roda vermelho **antes** de gerar a migração.
  > Evidência red: `dotnet test … --filter-class "*MigracaoCobrancaTests"` → 1 falhou: `PendingModelChangesWarning` (o modelo tinha mudanças sem migração). Depois da migração: verde (sobe, confere, desce, sobe).

### Implementação

- [x] T010 Domain: `PrecoExtra`/`PrecosExtras`, `Mensalidade`, `Ciclos`, `Inadimplencia`, `Fatura` (com `ItemFatura`, `CobrancaGateway`, `PagamentoFatura`), mudanças em `Licenca` e `Plano`; `Error.Codigos.GatewayIndisponivel` (T003–T006 verdes), em `src/Tarsys.Backoffice.Domain/Gestao/Cobranca/`, `Licencas/Licenca.cs`, `Planos/Plano.cs`, `Abstractions/Error.cs` — data-model
- [x] T011 Application: portas `IGatewayPagamento`, `ICobrancaRepositorio`, `IConsultasCobranca`; `Problemas` mapeia `GATEWAY_INDISPONIVEL` → 503, em `src/Tarsys.Backoffice.Application/Gestao/Cobranca/` e `src/Tarsys.Backoffice.Api/Http/Problemas.cs` — R5, R13
  > `IConsultasCobranca` nasce com as primeiras consultas (US2/US3). Leitura da Identidade pela Gestao via `Application.Contratos.IContatosDaEmpresa` (Administradores ativos e e-mail de quem pede o Pix, Art. III); `IEnderecosCobranca` para o link dos e-mails.
- [x] T012 Infrastructure: `MercadoPagoOpcoes` (validadas na partida: `https` fora de Development/Testes; token e segredo nunca no log), `AvisoMercadoPago`, `GatewayMercadoPago` (`HttpClient` tipado, timeout 10 s) (T007–T008 verdes), em `src/Tarsys.Backoffice.Infrastructure/Pagamentos/` — R6, R7, R15
- [x] T013 Mapeamentos EF (`PrecoExtra`, `Fatura` com `xmin`, `ItemFatura`, `CobrancaGateway`, `PagamentoFatura`, colunas novas de `Licenca` e `Plano`), índices únicos `(LicencaId, CicloInicio)`, `(Provedor, IdExterno)` e `(Produto, Tipo, Item)` com `TraducaoUnicidade`; seed `cobranca.*` (`BACKOFFICE.COBRANCA`); migração `AdicionarCobranca` gerada com `dotnet ef migrations add` + SQL de dados do motivo; SQL revisado (T009 verde), em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/` — R16
  > Migração `20261210173512_AdicionarCobranca`: 7 colunas, 5 tabelas, 4 linhas de seed (ids `0193a000-0000-7000-8001-…`), 10 índices e o `update` do motivo; Down tira tudo na ordem inversa.
- [x] T014 Escopo `backoffice.financeiro` no OpenIddict e política `MinhaEmpresaFinanceiro` (Bearer `conta-web`, escopo, cargo Administrador relido no banco); `appsettings` de Development/Testes com o escopo no `conta-web` (sem segredos), em `src/Tarsys.Backoffice.Api/Seguranca/` — R11
  > Os clientes OIDC vêm só de configuração (nenhum `appsettings` define o `conta-web`): o escopo entra pela variável `Oidc__Clientes__conta-web__Escopos__1` no Render e pela fábrica nos testes. O cargo relido no banco fica nos handlers (`ResolvedorAtor`), como na 005. O teste de arquitetura aceita `MinhaEmpresaFinanceiro` e o `AvisoMercadoPagoController` anônimo.

**Checkpoint**: suíte inteira verde (nenhuma regressão da 001–007).

---

## Phase 3: User Story 1 — Preços dos planos e dos extras (P1)

- [x] T015 [P] [US1] Integração: `PUT /planos/{id}/preco` (grava, remove, versão 409, negativo 400, plano inexistente 404); `GET/PUT /produtos/{produto}/precos-extras` (troca total, item fora 400, repetido 400, versão 409); `GET /licencas/{id}/mensalidade` com o exemplo da spec (149,90 + 59,90 + 39,90 = 249,70) e os avisos; auditoria de preço e extras, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/PrecosTests.cs` — US1, FR-001–FR-004
  > Evidência red: `dotnet test … --filter-class "*Cobranca.PrecosTests"` → 6 falharam (404/405: rotas inexistentes). Depois: 6/6 verdes; suíte inteira 945/945.
- [x] T016 [US1] Commands/queries `DefinirPrecoPlanoCommand`, `SubstituirPrecosExtrasCommand`, `ObterPrecosExtrasQuery`, `PreviaMensalidadeQuery` com validators; `StaffCobrancaController`; `precoMensal` na leitura do plano, em `src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/Precos.cs` e `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffCobrancaController.cs` (T015 verde)
  > Os contratos da 002 e da 007 passam a ignorar as rotas da 008 sob os mesmos prefixos (`/preco`, `/precos-extras`, `/mensalidade`, `/cobranca`, `/isencao`), que ficam no contrato da 008 (T031).

---

## Phase 4: User Story 2 — Fatura mensal (P1)

- [x] T017 [P] [US2] Integração: ativação paga — criar licença `Ativa` ou ativar `Trial` com mensalidade > 0 gera a primeira fatura (vencimento hoje + 3) e o e-mail "fatura disponível"; sem documento → 422 `errors.documento` e nada gravado; mensalidade zero ou isenta → sem fatura e sem exigir documento; `POST /licencas/{id}/cobranca/iniciar` (licença antiga: grava o ciclo, 409 se já tem, 422 sem documento), em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/AtivacaoPagaTests.cs` — FR-005, FR-027, R17, Q4, Q8
  > Evidência red (T017–T019): `dotnet build tests/Tarsys.Backoffice.IntegrationTests` → CS0246 `GerarFaturasDoDiaCommand` (4). Depois: 10/10 verdes; suíte inteira 955/955. A isenção na ativação é coberta na US5 (a rota de isenção nasce lá).
- [x] T018 [P] [US2] Integração: `GerarFaturasDoDiaCommand` com `FakeTimeProvider` — gera na data de geração (antecedência 5, parâmetro da empresa vence o do sistema), itens congelados, avança o ciclo; rodar de novo não duplica; `Trial`, `Suspensa`, `Cancelada`, isenta e empresa desativada não geram; mudança de preço depois da geração não altera a fatura (Q5), em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/GeracaoFaturasTests.cs` — FR-006, FR-008, Q5, Q6
- [x] T019 [P] [US2] Integração: concorrência — dois `GerarFaturasDoDiaCommand` em paralelo para a mesma licença e ciclo → uma fatura (índice único + trava da etapa), em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/ConcorrenciaFaturasTests.cs` — SC-002
- [x] T020 [US2] Ativação paga nos handlers da licença (documento, ciclo, primeira fatura, e-mail) e `IniciarCobrancaCommand`; `GerarFaturasDoDiaCommand` com trava `pg_try_advisory_xact_lock`; leitura dos parâmetros `cobranca.*`; e-mail pela fila, em `src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/Licencas.cs` e `Features/Cobranca/ProcessoDiario.cs` (T017–T019 verdes)
  > `Faturamento` (Application/Gestao/Cobranca) reúne ativação paga, geração do ciclo e e-mails; `GerarFaturasDoDiaCommand` devolve `ResultadoEtapa(Executou, Quantidade)` (Executou falso = outra instância tinha a trava). Isenta ou sem preço não gera, mas o ciclo anda. Reativar do staff só reajusta o ciclo (Q6).

---

## Phase 5: User Story 3 — Pix e aviso do gateway (P1)

- [x] T021 [P] [US3] Integração: `POST /empresa/faturas/{id}/pix` — cria a cobrança no falso e devolve código, QR e validade; pedir de novo devolve a mesma; expirada cria outra; fatura `Paga`/`Cancelada` → 409; licença cancelada → 422; gateway indisponível → 503 `GATEWAY_INDISPONIVEL` sem mudar a fatura; Gerente/Colaborador → 403; fatura de outra empresa → 404; `GET /empresa/faturas` e `/{id}` só da própria empresa, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/MinhasFaturasTests.cs` — FR-009, FR-021, Art. II
  > Evidência red (T021–T023): `dotnet build tests/Tarsys.Backoffice.IntegrationTests` → CS0246 `ConciliarCobrancasCommand` (2). Depois: 13/13 verdes; suíte inteira 968/968.
- [x] T022 [P] [US3] Integração: aviso — assinatura válida e order paga → fatura `Paga`, cobrança `Paga`, e-mail "pagamento confirmado"; repetido → 200 sem mudança; assinatura inválida, ausente ou velha → 401 sem mudança; valor diferente → `Conferir` sem baixa; order desconhecida → 200; consulta ao gateway falhando → 500; tópico diferente → 200 ignorado; acima do limite por IP → 429, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/AvisoGatewayTests.cs` — FR-010, FR-011, SC-003
- [x] T023 [P] [US3] Integração: `ConciliarCobrancasCommand` — cobrança paga no falso sem aviso vira pagamento; expirada no falso vira `Expirada`; falha do gateway não derruba o ciclo, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/ConciliacaoTests.cs` — FR-012
- [x] T024 [US3] `PedirPixCommand`, `ListarMinhasFaturasQuery`, `ObterMinhaFaturaQuery`, `RegistrarPagamentoGatewayCommand`, `ConciliarCobrancasCommand`; `MinhaEmpresaFaturasController`; `AvisoMercadoPagoController` (anônimo, limite por IP, valida, consulta, despacha), em `src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/{Pagamentos,MinhasFaturas}.cs` e `src/Tarsys.Backoffice.Api/Controllers/{Cobranca,Integracao}/` (T021–T023 verdes; fora de `Gestao`, que exige `[AdministrativeAccess]`)
  > O Administrador é relido no banco a cada pedido (`IContatosDaEmpresa.AdministradorAtivoAsync`). A validade do Pix vai até a data da suspensão (vencimento + tolerância), presa a [30 min, 30 dias]. Aviso: limite por IP `LimiteTentativas:AvisoGateway` (padrão 120/min); tópicos `order`/`orders`. Reativação por pagamento (US4) já mora em `Faturamento.ReativarSePuderAsync`.

---

## Phase 6: User Story 4 — Inadimplência (P1)

- [x] T025 [P] [US4] Integração: `MarcarVencidasCommand` e `EnviarLembretesCommand` (D+1 e D+3 uma vez cada); `SuspenderInadimplentesCommand` — no dia vencimento + 7 não suspende, no dia seguinte suspende com `Inadimplencia`, evento `ConfiguracaoTenantAlterada` para o produto, configuração com `Suspensa`, e-mail "licença suspensa", auditoria do sistema; tolerância da empresa vence a do sistema; prorrogação conta da nova data; fuso da empresa nas bordas; já suspensa ou cancelada não muda, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/InadimplenciaTests.cs` — FR-014, FR-015, SC-004
  > Evidência red (T025–T026): `dotnet build tests/Tarsys.Backoffice.IntegrationTests` → CS0246 `MarcarVencidasCommand` (24), `EnviarLembretesCommand` (8), `SuspenderInadimplentesCommand` (6). Depois: verdes; suíte inteira 980/980. A prorrogação é simulada por SQL aqui; a rota de prorrogar é testada na US5.
- [x] T026 [P] [US4] Integração: reativação — pagamento (aviso) da única vencida reativa a licença suspensa por inadimplência, com evento; com outra vencida, não reativa; suspensa pelo staff não volta com o pagamento; reativada segue o ciclo da data original sem cobrar os meses suspensos (Q6); `GET /api/v1/empresa` mostra `faturaVencida` e `suspensaoPrevistaEm` (Administrador e Gerente), em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/ReativacaoTests.cs` — FR-016, FR-017, FR-022
- [x] T027 [US4] Commands do processo diário (vencidas, lembretes, suspensão), reativação dentro de `RegistrarPagamento`, motivo da suspensão no fluxo do staff, aviso em `IGestaoConsulta` para `GET /empresa`; `CobrancaWorker` (Api/Workers, `PeriodicTimer` 1 h, despacha as cinco etapas, ligado por `Cobranca:Ativa`) (T025–T026 verdes), em `src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/ProcessoDiario.cs` e `src/Tarsys.Backoffice.Api/Workers/CobrancaWorker.cs`
  > `GET /api/v1/empresa`: `produtos[].cobranca = { faturaVencida, suspensaoPrevistaEm }` pela fatura vencida mais antiga, via `IGestaoConsulta.SuspensoesPrevistasAsync` (sem valores). Achado na implementação: uma fatura já existente para o ciclo derrubava a etapa inteira de geração (índice único na hora do commit); agora `GerarDoCicloAsync` confere antes (`FaturaDoCicloExisteAsync`), anda o ciclo e segue com as outras licenças.
- [x] T028 [US4] Integração: o `CobrancaWorker` ligado com intervalo curto gera a fatura de uma licença no dia (prova da ligação, sem esperar 1 h), em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/CobrancaWorkerTests.cs`
  > Evidência red: antes do registro do worker no `Program.cs` → "Expected ... to contain 2 item(s), but found 1". Depois: verde; o worker só é registrado com `Cobranca:Ativa=true`, e uma etapa que falha vai para o log sem parar as outras.

---

## Phase 7: User Story 5 — Staff acompanha e corrige (P2)

- [x] T029 [P] [US5] Integração: `GET /faturas` (filtros, paginação, ordem por vencimento) e `GET /faturas/{id}`; `POST /faturas/{id}/baixar` (observação obrigatória, reativa por inadimplência, cancela a cobrança pendente no falso), `/prorrogar` (data passada 400), `/cancelar`; ações em fatura final → 409; versão → 409; isenção (`PUT/DELETE /licencas/{id}/isencao`) impede a geração até a data; tudo auditado com o staff, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/FaturasStaffTests.cs` — FR-018–FR-020
  > Evidência red: 5/5 falharam (404 nas rotas de faturas, 405 na isenção). Depois: 5/5 verdes; suíte inteira 985/985. Auditoria do staff conferida por `UsuarioNome <> 'sistema'` (o staff entra pela chave, sem `UsuarioId`); a do processo diário por `UsuarioNome = 'sistema'`.
- [x] T030 [US5] `ListarFaturasQuery`, `ObterFaturaQuery`, `BaixarFaturaCommand`, `ProrrogarFaturaCommand`, `CancelarFaturaCommand`, `IsentarLicencaCommand`, `RemoverIsencaoCommand`; `StaffFaturasController` (rota `{acao:regex(^(baixar|prorrogar|cancelar)$)}`) (T029 verde), em `src/Tarsys.Backoffice.Application/Gestao/Features/Cobranca/Faturas.cs` e `src/Tarsys.Backoffice.Api/Controllers/Gestao/StaffFaturasController.cs`
  > A isenção ficou no `StaffCobrancaController` (rotas sob `licencas/`), as faturas no `StaffFaturasController`. `GET /empresas/{id}` ganhou em `licencas[]`: `proximoVencimento`, `isenta`, `isentaAte`, `motivoSuspensao`. Baixa e cancelamento pedem ao gateway o cancelamento das cobranças pendentes (melhor esforço).

---

## Phase 8: Contratos e "Pronto quando"

- [x] T031 [P] Contrato: rotas de `contracts/cobranca-api.openapi.yaml` contra o OpenAPI gerado (`OperacoesOpenApi`), com os filtros dos contratos 002/004/005/007 excluindo as rotas novas; `ContratoStaffTests` e `ContratoMinhaEmpresa` sem regressão, em `tests/Tarsys.Backoffice.IntegrationTests/Contratos/ContratoCobrancaTests.cs` — FR-024
  > 15 operações (o `{acao}` vira baixar, prorrogar e cancelar) iguais às do OpenAPI gerado; contratos 002–007 sem regressão (todos os testes de `Contratos` verdes). Teste de verificação de código já pronto: passou de primeira, sem fase vermelha.
- [x] T032 Integração: "Pronto quando" (FR-026) de ponta a ponta com o falso, em `tests/Tarsys.Backoffice.IntegrationTests/Cobranca/ProntoQuandoCobrancaTests.cs` — SC-001
  > Verde de primeira (verificação das US1–US5 juntas): preço no BOT_INICIAL e no extra, fatura do ciclo com dois itens, Pix pago pelo aviso, suspensão com evento assinado ao receptor do Bot e configuração `Suspensa`, baixa do staff reativa.

---

## Phase 9: Docs e polimento

- [ ] T033 [P] `docs/front/18-staff-precos-e-extras.md` e `19-staff-faturas.md` (novos): preço do plano, catálogo de extras, prévia, lista e detalhe de faturas, baixa, prorrogar, cancelar, conferência, isenção, iniciar cobrança; diagramas, estados e todos os erros — SC-006
- [ ] T034 [P] `docs/front/20-minha-empresa-faturas.md` (novo): lista e detalhe, "Pagar com Pix" (QR do `qrBase64` ou gerado do `codigoPix`, copia-e-cola, validade, aguardando confirmação consultando a fatura a cada 5 s por até 10 min), avisos de vencida e suspensão prevista, 503 — SC-006
- [ ] T035 [P] `docs/front/00` (`GATEWAY_INDISPONIVEL`), `09` (aviso de cobrança em `GET /empresa`), `12` (prévia, próximo vencimento, isenção, motivo da suspensão, 422 do documento, iniciar cobrança), `16` (preço do plano) e `README` (18, 19, 20)
- [ ] T036 [P] `docs/contratos/erros.md` (`GATEWAY_INDISPONIVEL`), `token.md` (escopo `backoffice.financeiro`), `README` (aviso de entrada do Mercado Pago); `docs/padroes/README.md` (seção 008: porta de gateway com falso, aviso com HMAC, worker que despacha commands com trava por etapa, dinheiro em centavos); `docs/processo/homologacao-render.md` (variáveis do R15, URL do aviso, `Cobranca__Ativa`, migração); visão §8.1 (preço no plano) e roadmap (008)
- [ ] T037 Checklist final (constituição §13): `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, `dotnet test` (suíte inteira, SC-005), migração revisada, links dos docs, nenhum segredo nos arquivos (`git grep` por `APP_USR`, `TEST-` e `AccessToken` com valor); `revisao.md` com desvios, achados e o que depende do Lucas

---

## Dependências e ordem

- Setup (T001–T002) e Foundational (T003–T014) antes de tudo.
- US1 (T015–T016) antes de US2 (T017–T020): a fatura precisa do preço.
- US3 (T021–T024) depende de US2 (fatura existente).
- US4 (T025–T028) depende de US2 (vencidas) e de US3 (reativação pelo pagamento).
- US5 (T029–T030) depende de US2; a baixa reusa a reativação da US4.
- Phase 8 depois das histórias; Phase 9 por último (T033–T036 em paralelo, T037 fecha).

## Paralelo

- T001 e T002 juntas; T003–T008 juntas; T009 sozinha (banco à parte).
- Testes de cada fase marcados [P] juntos (arquivos diferentes).
- T033–T036 juntas.

## Estratégia

MVP = Foundational + US1 + US2 + US3 (cobrar e receber). Depois US4 (suspensão automática) e US5 (ferramentas do staff). O "Pronto quando" (T032) fecha a feature. O worker fica desligado (`Cobranca:Ativa=false`) até o Lucas ligar na homologação.
