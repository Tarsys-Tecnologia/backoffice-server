# Revisão da feature 008 — Cobrança e gateway (G5)

Registro das verificações da fase final (T037). As evidências de cada task estão sob ela no [tasks.md](tasks.md).

## Commits (branch `008-cobranca-e-gateway`)

| Fase | Commit |
|---|---|
| Spec (G1) e plano (G2) | `34b4a39`, `e3c78f6` |
| Fundação: domínio, porta e adaptador do Mercado Pago, migração `AdicionarCobranca` | `008b59d` |
| US1: preço do plano, catálogo de extras, prévia | `0cd1bbf` |
| US2: ativação paga, primeira fatura, geração diária (e a base da US3, ver Desvios) | `3541de6` |
| US3: Pix da fatura, aviso do Mercado Pago, conciliação | `c8a146a` |
| US4: vencida, lembretes, suspensão, reativação, worker | `4fad6c4` |
| US5: faturas e isenção pelo staff | `0b0345d` |
| Fase 8: contrato e "Pronto quando" | `a3fbec8` |
| Docs do front, contratos, padrões, Render, visão, roadmap e esta revisão | o commit `docs(008)` seguinte a `a3fbec8` |

## Checagem final (constituição §13)

- `dotnet build -warnaserror`: 0 avisos, 0 erros.
- `dotnet format --verify-no-changes`: limpo.
- `dotnet test`: 987 de 987 (unitários, arquitetura e integração).
- Migração `AdicionarCobranca` revisada: o `Up` só acrescenta (7 colunas, 5 tabelas, 4 linhas de seed, 10 índices) e roda um `update` de dados (`MotivoSuspensao = 'Staff'` nas licenças já suspensas); todos os `Drop` estão no `Down`. Teste sobe, confere, desce e sobe.
- Nenhum pacote NuGet novo: Mercado Pago por HTTP, sem SDK, atrás de `IGatewayPagamento`.
- Nenhum segredo: `git grep` por `APP_USR-`, `TEST-<números>` e `AccessToken`/`SegredoAviso` com valor → nada. Os `appsettings` não têm as chaves do Mercado Pago; os testes usam um segredo de teste do `GatewayPagamentoFalso`. Nenhum teste chama a internet.
- Worker desligado por padrão (`Cobranca:Ativa=false`).
- Links dos docs alterados conferidos por script: 0 quebrados.
- Quickstart: a parte automática é a suíte acima; a parte manual (Pix de teste de verdade) é na homologação, depois do que depende do Lucas (abaixo).

## Ordem do trabalho (Art. VI)

Teste antes do código em todas as histórias, com o vermelho registrado no tasks.md. Exceção registrada:

- **Fase 8 (T031, T032):** verdes de primeira, porque as histórias já estavam prontas; valem como prova de ponta a ponta e do contrato, não como guia do código.

## Desvios do plano (aprovados ou registrados)

- **Aprovados no G2:** `POST /api/v1/licencas/{id}/cobranca/iniciar` para licenças Ativas antigas (R17) e o aviso de fatura vencida em `GET /api/v1/empresa`, também para o Gerente (sem valores).
- **Commit da US2 com a base da US3:** `Ciclos.InicioDoDia`, `IContatosDaEmpresa.AdministradorAtivoAsync`, `Faturamento.AplicarSituacaoGatewayAsync` e `ReativarSePuderAsync` entraram no `3541de6`, porque o `Faturamento` nasceu inteiro ali. Testados na US3 e na US4.
- **Validade do Pix:** até a data prevista da suspensão (vencimento + tolerância, no fuso da empresa), presa entre 30 min e 30 dias; pedir de novo enquanto vale devolve a mesma cobrança.
- **E-mail do pagador:** o do acesso que pede o Pix; sem ele, o contato da empresa; sem nenhum, 422.
- **Limite próprio para o aviso:** `LimiteTentativas:AvisoGateway` (padrão 120 por minuto por IP) na rota do aviso; os testes sobem o limite.
- **Tópico do aviso:** aceita `order` e `orders` (o guia e a integração do NexusBot divergem); outro tópico ou order desconhecida → 200 sem efeito.
- **Auditoria do staff:** conferida por `UsuarioNome <> 'sistema'`, porque o staff entra pela chave, sem `UsuarioId`; a do processo diário por `UsuarioNome = 'sistema'`.
- **Isenção no `StaffCobrancaController`** (rotas sob `licencas/`), faturas no `StaffFaturasController`; ação de fatura por `{acao:regex(^(baixar|prorrogar|cancelar)$)}` (outra → 404).
- **Contratos 002 e 007:** ignoram as rotas da 008 sob os mesmos prefixos, que ficam no contrato da 008.

## Achados

- **Etapa de geração derrubada por uma fatura já existente:** o índice único do ciclo falhava no commit e desfazia a etapa inteira, para todas as licenças. Corrigido no US4 (`FaturaDoCicloExisteAsync` antes de criar; o ciclo anda e a etapa segue). Virou regra em [padrões](../../docs/padroes/README.md) ("Um item ruim não derruba a etapa").
- **Campos do Mercado Pago:** conferidos sem chamar a API, pelo guia do plugin oficial (atualizado em 2026-06-22) e pela integração do NexusBot em produção (T010, no tasks.md). O que só se confirma com a conta de teste: nome do tópico no painel, `qr_code_base64` presente, valor em `total_paid_amount`. O adaptador tolera as duas formas do tópico e o QR ausente (o front gera do `codigoPix`).
- **`ExtraIlimitado`:** sobrescrita "sem limite" sobre um plano com limite não vira item cobrado, só aviso na prévia (Q3). Se a Tarsys quiser cobrar um valor fixo por "ilimitado", é feature nova.
- **Testes da 008 rodam sobre o banco compartilhado:** as etapas diárias processam todas as licenças do banco de teste; os cenários usam datas e empresas próprias e conferem só as suas.

## Padrões

- CQRS próprio: um command ou query por caso de uso, com validator; regra compartilhada no `Faturamento` (Application) e no domínio (`Fatura`, `Licenca`, `Mensalidade`, `Ciclos`, `Inadimplencia`), que devolvem `Result`.
- Controllers finos: `StaffCobrancaController`, `StaffFaturasController`, `MinhaEmpresaFaturasController`, `AvisoMercadoPagoController` (anônimo, com `[LoggerMessage]`).
- Leitura por projeção (`ConsultasCobranca`), `AsNoTracking`. Gestao e Identidade só por `Application.Contratos`.
- Worker que só despacha commands, com trava por etapa.
- Uma migração aditiva; o `Down` desfaz.

## O que depende do Lucas

1. **Conta e credenciais do Mercado Pago** (de teste para a homologação): Access Token e a assinatura secreta dos webhooks, postos só no painel do Render.
2. **URL pública do aviso** registrada no painel do Mercado Pago (tópico Order): `https://<API>/api/v1/integracao/mercadopago/avisos`.
3. **Variáveis no Render** ([homologação §3.3](../../docs/processo/homologacao-render.md)).
4. **Quando ligar a cobrança** (`Cobranca__Ativa=true`), depois de pôr preço nos planos, CPF/CNPJ no piloto e **Iniciar cobrança** na licença.
5. **G3** (revisão do código) e o **merge** da branch.
