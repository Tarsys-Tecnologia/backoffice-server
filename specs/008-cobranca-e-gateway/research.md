# Research: Cobrança e gateway de pagamento

Decisões técnicas da 008. Legenda como na spec: **[Lucas]**, **[Proposta]**, **[Builder]**. Fontes: o código da 001–007, a integração Pix do NexusBot com o Mercado Pago (`NexusBot/src/NexusBot.Infrastructure/Services/Pix/`, API de Orders, aviso com `x-signature`) e o guia de webhooks do plugin do Mercado Pago instalado na máquina. **Nenhuma chamada ao Mercado Pago** foi feita no plano; o que depende da documentação viva está marcado **[Builder: conferir]** e é conferido na implementação, antes do primeiro teste de integração do adaptador.

## R1. Preço no plano e catálogo de extras **[Proposta, sobre a spec]**

- **Decisão:** `Plano.PrecoMensal` (`bigint` em centavos, nulo = sem preço). Tabela nova `gestao.PrecoExtra` (`Produto`, `Tipo` `Limite | Modulo`, `Item` = chave do catálogo de limites ou código do módulo, `PrecoUnitario` em centavos), única por `(Produto, Tipo, Item)`. O staff grava o catálogo do produto inteiro de uma vez (`PUT /api/v1/produtos/{produto}/precos-extras`); a troca é total, com uma versão do conjunto (hash dos itens) para detectar conflito [Proposta].
- **Por quê:** centavos em inteiro evitam arredondamento; o catálogo por produto espelha os limites fixos da 007 (Q2) e os módulos fixos (Q7).
- **Alternativa descartada:** `decimal` no banco e no domínio: funciona, mas o gateway e a fatura trabalham com duas casas; inteiro em centavos deixa a soma exata e o JSON sem ambiguidade (`14990`).

## R2. Mensalidade como função pura **[Lucas, Q3; Proposta]**

- **Decisão:** `Mensalidade.Calcular(plano, sobrescrita, modulosLigadosPorExcecao, precosExtras)` no Domain devolve itens (`Plano` e cada `Extra`) e avisos. Excedente por limite = `max(0, sobrescrita − limite do plano)` quando os dois existem; sobrescrita "sem limite" sobre plano com limite → aviso `ExtraIlimitado`, sem item (Q3); excedente sem preço → aviso `ExtraSemPreco`, sem item. Módulo ligado por exceção com preço → item; sem preço → aviso.
- **Uso:** a prévia do staff (FR-004) e a geração da fatura (FR-006) chamam a mesma função; a fatura congela o resultado em `ItemFatura`.

## R3. Ciclo da licença **[Lucas, Q4, Q5, Q6; Proposta]**

- **Decisão:** `Licenca` ganha `DiaVencimento` (1–31, nulo até a primeira ativação paga), `ProximoVencimento` (`date`, no fuso da empresa), `IsentaAte` / `MotivoIsencao` / `Isenta` e `MotivoSuspensao` (`Staff | Inadimplencia`, nulo fora de `Suspensa`). Funções puras: `Ciclos.Proximo(dia, depoisDe)` (29–31 → último dia do mês) e `Ciclos.DataGeracao(vencimento, antecedencia)`.
- **Ativação** (criar `Ativa` ou `Trial → Ativa`, FR-005, Q4): se a mensalidade > 0 e não isenta, grava `DiaVencimento` = dia da ativação no fuso da empresa e gera **na mesma transação** a primeira fatura, vencendo em hoje + `cobranca.diasPrimeiroVencimento`; `ProximoVencimento` passa a ser o mesmo dia no mês seguinte.
- **Sem pró-rata** (Q5): mudar plano ou extras não toca na fatura aberta.
- **Suspensa** (Q6): não gera fatura; ao reativar, `ProximoVencimento` avança para o primeiro vencimento futuro do mesmo dia (não cobra os meses suspensos) [Proposta]. Licença `Ativa` com mensalidade zero não tem ciclo.

## R4. Fatura, itens, cobrança e pagamento **[Proposta]**

- **Decisão:** schema `gestao`, tabelas `Fatura` (`Id`, `EmpresaId`, `LicencaId`, `CicloInicio`, `CicloFim`, `Vencimento`, `VencimentoOriginal`, `Situacao`, `Total` em centavos, `Conferir` bool, `MotivoConferencia`, `CriadaEm`, `PagaEm`, `CanceladaEm`, `MotivoCancelamento`, `xmin`), `ItemFatura` (`FaturaId`, `Ordem`, `Tipo`, `Descricao`, `Quantidade`, `PrecoUnitario`, `Total`), `CobrancaGateway` (`FaturaId`, `Provedor`, `IdExterno`, `ReferenciaExterna`, `CodigoPix`, `QrBase64`, `ExpiraEm`, `Situacao`, `CriadaEm`) e `PagamentoFatura` (`FaturaId`, `Forma` `Gateway | Manual`, `IdExterno` nulo, `Valor`, `PagoEm`, `Observacao`, `RegistradoPor`).
- **Unicidade:** índice único `(LicencaId, CicloInicio)` em `Fatura` (FR-006, SC-002); índice único `(Provedor, IdExterno)` em `PagamentoFatura` (idempotência do aviso, SC-003). Violação traduzida por `TraducaoUnicidade` (409 ou "já feito").
- **Agregado:** `Fatura` com `Itens`, `Cobrancas` e `Pagamentos`; transições em `Fatura.Aplicar` (como `Licenca`): `Aberta → Vencida | Paga | Cancelada`, `Vencida → Paga | Cancelada`; `Prorrogar` (só não final, data futura) volta `Vencida → Aberta`.
- **Por que no `gestao`:** a fatura nasce da licença e muda a licença (suspensão); FK dentro do mesmo schema (Art. III).

## R5. Gateway atrás de uma porta, com implementação falsa nos testes **[Proposta; pedido do Lucas]**

- **Decisão:** porta `IGatewayPagamento` na Application:
  - `CriarCobrancaPixAsync(PedidoCobranca, ct)` → `CobrancaCriada(IdExterno, CodigoPix, QrBase64, ExpiraEm)` ou erro `GatewayIndisponivel`;
  - `ConsultarAsync(idExterno, ct)` → `SituacaoCobranca(IdExterno, ReferenciaExterna, Paga, ValorPago, PagaEm)` ou `null`;
  - `CancelarAsync(idExterno, ct)` (melhor esforço);
  - `AvisoAutentico(AvisoRecebido, agora)` → bool.
- **Implementações:** `GatewayMercadoPago` (Infrastructure, `HttpClient` tipado, sem SDK — Art. IX) e `GatewayPagamentoFalso` (projeto de testes de integração), registrado pela `BackofficeFactory` no lugar do real. O falso guarda as cobranças em memória, deixa o teste "pagar" uma cobrança e gera o aviso assinado com o mesmo algoritmo (R7). **Nenhum teste chama a internet.**
- **Teste do adaptador real sem rede:** unitários do `GatewayMercadoPago` com um `HttpMessageHandler` falso conferem o pedido montado (URL, `Authorization`, `X-Idempotency-Key`, corpo) e o parse das respostas gravadas como arquivo de exemplo (formato da documentação, [Builder: conferir]).

## R6. Mercado Pago: API de Orders com Pix **[Lucas, Q1, Q2; Builder: conferir]**

Baseado no que o NexusBot já usa em produção de teste:

- **Criar:** `POST https://api.mercadopago.com/v1/orders`, `Authorization: Bearer <MercadoPago:AccessToken>`, `X-Idempotency-Key: <id da cobrança no Backoffice>`; corpo `type = online`, `processing_mode = automatic`, `external_reference = <id da fatura>`, `total_amount` em reais com duas casas (texto), `payer.email` do Administrador (e identificação CPF/CNPJ da empresa, Q8), `transactions.payments[0].payment_method = { id: "pix", type: "bank_transfer" }` e `expiration_time` em duração ISO 8601 (mínimo 30 min, máximo 30 dias). Resposta: `id` da order e o código Pix em `transactions.payments[0].payment_method.qr_code` (e a imagem, quando vier, em `qr_code_base64`).
- **Consultar:** `GET /v1/orders/{id}`; paga = `status = processed` e `status_detail = accredited`, valor em `total_paid_amount`.
- **Cancelar:** `POST /v1/orders/{id}/cancel` com idempotência.
- **Validade da cobrança:** até o vencimento da fatura + tolerância, presa a [30 min, 30 dias]; pedir de novo depois de expirada cria outra cobrança (a antiga fica `Expirada`).
- **Ambientes:** credenciais de teste do Mercado Pago na homologação; de produção só em produção. O pagador de teste (usuário de teste do Mercado Pago) vem de configuração opcional (`MercadoPago:PagadorTeste:Email`), como no NexusBot.
- **A conferir na implementação [Builder]:** campos exatos de resposta (QR em imagem), se a identificação do pagador é aceita na order, os valores de `status_detail` e o tópico do aviso (`order`). Se a documentação mudar, muda só o adaptador.

## R7. Aviso do Mercado Pago (webhook de entrada) **[Proposta]**

- **Rota:** `POST /api/v1/integracao/mercadopago/avisos` (pasta `Controllers/Integracao/`, anônima, fora do CSRF e do rate limit de login; com limite próprio por IP para não virar alvo de abuso) [Proposta].
- **Autenticidade:** `x-signature: ts=<ts>,v1=<hex>` e `x-request-id`; HMAC-SHA256 com `MercadoPago:SegredoAviso` sobre o manifesto `id:<data.id>;request-id:<x-request-id>;ts:<ts>;` (partes ausentes omitidas; `data.id` alfanumérico em minúsculas), comparação em tempo constante, janela de 10 min contra replay (ts em segundos ou milissegundos). Mesmo algoritmo do NexusBot.
- **Processo:** assinatura inválida → 401 sem tocar em nada (log com `correlationId`); válida → **consulta a order no gateway** (nunca confia no corpo) e, se paga, despacha `RegistrarPagamentoGatewayCommand` (idempotente pelo índice único do R4). Responde 200 rápido; se a consulta falhar, responde 500 para o Mercado Pago tentar de novo (ele reenvia por até 24 h) e a conciliação (R9) cobre o resto.
- **Valor diferente do total:** não dá baixa; marca `Fatura.Conferir = true` com o motivo (FR-011).

## R8. Processo diário de cobrança **[Proposta]**

- **Worker** `CobrancaWorker` (Api/Workers, `PeriodicTimer` de 1 h com `TimeProvider`, como o `OutboxWorker`): a cada ciclo despacha, num escopo próprio, os commands do sistema, cada um na própria transação:
  1. `GerarFaturasDoDiaCommand` — licenças `Ativa`, não isentas, com `ProximoVencimento − antecedência ≤ hoje` (no fuso de cada empresa); gera a fatura e avança `ProximoVencimento`.
  2. `MarcarVencidasCommand` — faturas `Aberta` com vencimento < hoje → `Vencida` + lembrete D+1.
  3. `EnviarLembretesCommand` — lembrete em D+`cobranca.lembreteDias`.
  4. `SuspenderInadimplentesCommand` — `Vencida` há mais que `cobranca.toleranciaDias` (Empresa → Sistema) → licença `Suspensa` com `MotivoSuspensao = Inadimplencia`, pelo `AvisosProdutos` (evento) e auditoria do sistema.
  5. `ConciliarCobrancasCommand` — consulta no gateway as cobranças `Pendente` não expiradas (no máximo N por ciclo) e registra os pagamentos não avisados.
- **Idempotência e concorrência:** cada command é seguro para rodar de novo (estado + índices únicos); duas instâncias da API são separadas por `pg_try_advisory_xact_lock('cobranca:<etapa>')` — quem não pega a trava pula o ciclo [Proposta]. Hoje a homologação roda uma instância.
- **Teste:** os commands são testados direto (com `FakeTimeProvider`), sem esperar o worker; um teste liga o worker com intervalo curto só para provar a ligação.
- **Lembretes já enviados** ficam em `Fatura.LembretesEnviados` (bits D+1 e D+N) para não repetir [Proposta].

## R9. Reativação automática e motivo da suspensão **[Lucas, Q6; Proposta]**

- **Decisão:** `RegistrarPagamento` (gateway ou manual) muda a fatura para `Paga` e, se a licença está `Suspensa` com `MotivoSuspensao = Inadimplencia` e não tem outra fatura `Vencida`, aplica `Reativar` e avisa o produto (`ConfiguracaoTenantAlterada`) na mesma transação. Suspensão pelo staff grava `MotivoSuspensao = Staff` e nunca volta sozinha. Reativar pelo staff limpa o motivo.
- **Migração:** licenças `Suspensa` existentes ficam com `MotivoSuspensao = Staff` (SQL de dados, aditivo).

## R10. Parâmetros de cobrança **[Proposta]**

- **Decisão:** módulo interno `BACKOFFICE.COBRANCA` e definições em seed (como os `auth.*` da 001, `HasData`), escopos `Sistema | Empresa`, só o staff altera: `cobranca.antecedenciaDias` (int, 5, 1–28), `cobranca.toleranciaDias` (int, 7, 0–60), `cobranca.lembreteDias` (int, 3, 1–30), `cobranca.diasPrimeiroVencimento` (int, 3, 0–30) [3 = Lucas, Q4]. Ficam fora da API de definições da 007 (como os `auth.*`).

## R11. Área "Minha empresa": escopo e rotas **[Lucas, Q7]**

- **Decisão:** escopo novo `backoffice.financeiro` no OpenIddict, liberado ao `conta-web` (configuração `Oidc:Clientes:conta-web:Escopos`), e política `MinhaEmpresaFinanceiro` = a `MinhaEmpresa` da 005 com o escopo novo e cargo **Administrador** (o cargo é relido no banco a cada pedido, como o `ResolvedorAtor`). Rotas `GET /api/v1/empresa/faturas`, `GET /api/v1/empresa/faturas/{id}`, `POST /api/v1/empresa/faturas/{id}/pix`. A empresa vem do token; fatura de outra empresa → 404 (Art. II).
- **`GET /api/v1/empresa`** ganha por produto `cobranca: { faturaVencida: bool, suspensaoPrevistaEm: date|null }` (FR-022), visível a Administrador e Gerente (só o aviso, sem valores) [Proposta].

## R12. Documento obrigatório na ativação paga **[Lucas, Q8]**

- **Decisão:** ao criar licença `Ativa` ou ativar `Trial`, se a mensalidade > 0 e não isenta, exige `Empresa.Documento` válido (a validação de CPF/CNPJ já existe em `Domain/Gestao/Empresas/Valores.cs`); sem ele → `422 REGRA_NEGOCIO` com `errors.documento`. A conferência fica no handler (precisa da empresa e do preço), não na entidade `Licenca`.

## R13. Erros novos **[Proposta]**

- `GATEWAY_INDISPONIVEL` (503): o gateway não respondeu ou deu 5xx ao criar a cobrança. O `detail` pede para tentar em alguns minutos. Entra em `Error.Codigos`, no `Problemas` (503) e em `docs/contratos/erros.md`.
- Demais casos nos códigos de sempre: `409 CONFLITO` (fatura final), `404` (fatura de outra empresa), `422 REGRA_NEGOCIO` (documento, pedir Pix de fatura de licença cancelada), `400 VALIDACAO`.

## R14. E-mails **[Proposta]**

- Pela fila da 001 (`IFilaEmail`, conteúdo cifrado), na transação do command: "Fatura disponível", "Lembrete" (D+1 e D+N), "Licença suspensa por pendência", "Pagamento confirmado". Destinatários: Administradores ativos da empresa com e-mail. Valores e vencimento no fuso da empresa, em pt-BR. Sem dado de pagamento no e-mail além do valor e do link para a área "Minha empresa" (configuração `Cobranca:UrlFaturas`).

## R15. Configuração e segredos **[Proposta]**

| Chave (variável no Render) | Uso | Obrigatória |
|---|---|---|
| `MercadoPago__AccessToken` | Token da aplicação no Mercado Pago (teste na homologação) | Sim, para pedir Pix; sem ela a API sobe e `POST .../pix` responde `503 GATEWAY_INDISPONIVEL` com aviso no log |
| `MercadoPago__SegredoAviso` | Assinatura secreta dos avisos (painel do Mercado Pago) | Sim, para aceitar avisos; sem ela todo aviso → 401 |
| `MercadoPago__UrlAviso` | URL pública do aviso (`https://<api>/api/v1/integracao/mercadopago/avisos`), registrada no painel | Sim em Staging/Production |
| `MercadoPago__PagadorTeste__Email` | Usuário de teste do Mercado Pago como pagador (só homologação) | Não |
| `Cobranca__UrlFaturas` | Link dos e-mails para a área "Minha empresa" | Não (sem ela, o e-mail vai sem link) |
| `Cobranca__Ativa` | Liga o worker de cobrança (`false` por padrão até o Lucas ligar) | Não |
| `Oidc__Clientes__conta-web__Escopos` | acrescentar `backoffice.financeiro` | Sim, para a "Minha empresa" ver faturas |

- Validadas na partida (como o `EnderecosSuporte` da 006): `https` fora de Development e Testes; o token e o segredo nunca vão para o log. Nada disso em arquivo versionado: `appsettings` só com chaves vazias.

## R16. Migrações **[Proposta; Art. VIII]**

- **Uma migração** no `GestaoDbContext`, `AdicionarCobranca`: coluna `Plano.PrecoMensal` (nula); colunas da `Licenca` (`DiaVencimento`, `ProximoVencimento`, `Isenta` default `false`, `IsentaAte`, `MotivoIsencao`, `MotivoSuspensao` nulas); tabelas `PrecoExtra`, `Fatura`, `ItemFatura`, `CobrancaGateway`, `PagamentoFatura`; índices únicos; seed das quatro definições `cobranca.*`; SQL de dados `MotivoSuspensao = 'Staff'` nas licenças já suspensas. `Down` desfaz tudo; teste sobe, confere, desce e sobe (como a 007).
- Nenhuma licença existente ganha ciclo na migração: o ciclo nasce na próxima ativação ou quando o staff "ativar a cobrança" da licença (ver R17).

## R17. Licenças já ativas antes da 008 **[Proposta]**

- **Decisão:** licença `Ativa` existente não começa a ser cobrada sozinha. O staff liga a cobrança dela (`POST /api/v1/licencas/{id}/cobranca/iniciar` com a data do primeiro vencimento), o que grava o ciclo e gera a primeira fatura na data. Evita cobrar o piloto por surpresa no deploy.
- **Por quê:** a migração não deve mudar o que o cliente paga (mesmo espírito do SC-004 da 007).
