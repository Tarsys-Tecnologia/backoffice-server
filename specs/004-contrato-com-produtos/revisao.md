# Revisão da feature 004 — Contrato com os produtos

Registro das verificações da fase final (T037–T044). Provas de "teste falha pelo motivo certo" de cada história estão sob as tasks no [tasks.md](tasks.md).

## T037 e T038 — Contratos (Art. VII, FR-020, SC-003)

- **Rotas e métodos:** `ContratoProdutosTests` compara as operações de [`configuracao-api`](contracts/configuracao-api.openapi.yaml) (1) e de [`staff-produtos-api`](contracts/staff-produtos-api.openapi.yaml) (6: desativar e reativar empresa, provisionar, listar falhas, reenviar um, reenviar por destino) com o OpenAPI gerado, nos dois sentidos. A leitura dos contratos passou para `Contratos/OperacoesOpenApi.cs`, usada também pelo `ContratoLoginUnicoTests` da 003, que continua verde. O parser agora aceita o enum de `{acao}` antes ou depois da linha do método.
- **Corpos reais contra os schemas:** `ContratoEventosTests` valida, contra `docs/contratos/`, a configuração do CRM e do Bot (empresa ativa e desativada), `TenantProvisionado` v2 e `ConfiguracaoTenantAlterada` v1 dos dois produtos, e `AcessoRevogado` v1 em cada motivo (`Desativado` para os dois produtos, `Alterado`, `SenhaAlterada`), capturados no receptor como o produto recebe.

## T039 — "Pronto quando" (FR-021, SC-001)

`ProntoQuandoTests`: empresa nova + licença do CRM → `TenantProvisionado` v2 assinado e válido no receptor do CRM → configuração lida com o token do `crm-api` → colaborador entra no CRM e o validador de referência aceita o token → staff desativa o acesso → `AcessoRevogado` assinado chega, o validador recusa o token de antes (`iat < revogadoEm`) e o refresh não renova → acesso reativado, login novo, token aceito.

## T040–T042 — Documentação

- **Front (SC-008):** `docs/front/07`, `10`, `12` e `13` atualizados nas histórias; `14-staff-entregas-com-falha.md` novo; índice com o estado de cada fluxo. Conferido: as rotas citadas existem com o mesmo método e os campos batem com os DTOs.
- **[Aviso ao CRM e ao Bot](aviso-crm-bot.md) (FR-022):** configuração (token, ETag, 404, `ativa`), catálogo de módulos, `limites` vazio, os três eventos com quando e o que fazer, a regra da §7.5 em segundos, retentativas e reenvio, destinos e segredos. **Não enviado** a outros repositórios: depende do OK do Lucas.
- **[`docs/contratos/eventos/README.md`](../../docs/contratos/eventos/README.md):** nova seção "Quem emite, quando e para quem" (operação → evento → produto); v1 do `TenantProvisionado` descontinuada (FR-013).
- **[`docs/padroes/README.md`](../../docs/padroes/README.md):** seção da 004 (porta entre módulos em `Application/Contratos`, `AvisosProdutos` só no sucesso, `IAuditoria` explícita, `Controllers/Integracao`, ETag, administração da outbox).
- **[`docs/processo/homologacao-render.md`](../../docs/processo/homologacao-render.md):** seção 3.2 (variáveis `Outbox__Destinos__CRM__*` e `__TARSYSBOT__*`, migração da 004, empresa do piloto e reenvio). Só orientação: nada foi mexido no Render.

## T043 — Quickstart (rodado em 2026-12-05)

- `dotnet build -warnaserror`: 0 avisos. `dotnet format --verify-no-changes`: limpo. `dotnet test`: **622 aprovados, 0 falhas**.
- **Roteiro manual 1–8 num ambiente parecido com o Render:** rede Docker `172.33.0.0/16` com Postgres 18, Mailpit e a imagem do `Dockerfile` (`tarsys-backoffice:004-local`) em **Staging**, com certificados do `gerar-certificado`, `Proxy__RedesConfiaveis__0` = a rede, pedidos com `X-Forwarded-For`/`X-Forwarded-Proto` e um receptor no formato do CRM/Bot no PC (confere a assinatura HMAC). Roteiro em Node fora do repositório, seguindo o quickstart:
  1. Destinos `CRM` e `TARSYSBOT` configurados por variável de ambiente.
  2. Licença `Trial` do CRM → `TenantProvisionado` v2 assinado, sem `admin`, unidades com os mesmos ids e os 5 módulos do CRM.
  3. Token do `crm-api` → configuração 200 com `ETag` = `versao`, `limites` vazio; `If-None-Match` → 304; `crm-api` lendo `TARSYSBOT` → 403; `bot-api` lendo `CRM` → 403.
  4. Unidade renomeada → `ConfiguracaoTenantAlterada` para o CRM; `ETag` mudou.
  5. Colaborador sem e-mail, senha provisória (gera `AcessoRevogado` `SenhaAlterada`), troca obrigatória (outro `SenhaAlterada`), token do CRM. Staff desativa → `AcessoRevogado` `Desativado` com `revogadoEm` sem fração, `iat` do token antigo < `revogadoEm`, renovação recusada. **SC-002: o evento chegou ao receptor 3,5 s depois do pedido de desativação** (worker a cada 5 s; meta ≤ 1 min). Reativado, o token novo tem `iat >= revogadoEm`.
  6. Empresa desativada → só `ConfiguracaoTenantAlterada` (nenhum `AcessoRevogado`), configuração com `empresa.ativa = false`, renovação e `entrar` recusados, desativar de novo → 422; reativada → entra de novo.
  7. Receptor devolvendo 400 → `Falhou` na primeira tentativa; `GET /api/v1/outbox/falhas` mostra o item sem corpo; `POST /api/v1/outbox/{id}/reenviar` → 204 → entregue com o mesmo `eventId` (header e corpo).
  8. `POST /api/v1/empresas/{id}/produtos/CRM/provisionar` → 202 → novo `TenantProvisionado` v2 com os dados atuais.
- **Conferido no ambiente depois do roteiro:** nenhum segredo dos destinos, dos clientes de serviço, a chave do staff ou a senha nova no log (tokens aparecem como `[redacted]`); a outbox só tem ids e motivos; auditoria com `Gestao.Licenca/Reprovisionar` e `Comum.Outbox/Reenviar`.
- **SQL das migrações (Art. VIII):** [`sql/gestao.sql`](sql/gestao.sql) só cria `gestao."Modulo"` (FK para `ProdutoTarsys`, check do código), insere os 10 módulos, cria o índice único `(Produto, Ordem)` e grava o histórico; nada destrutivo. Aplicado num Postgres 18 vazio na ordem 001 → 002 → 003 → 004 → 004 de novo: sem erro, 10 módulos, 5 migrações da Gestao no histórico; o schema resultante é **idêntico** (`pg_dump -s` dos três schemas) ao do banco migrado pela imagem ao subir.
- **Não coberto:** o Render real (destinos dos produtos ainda não existem) e um receptor real do CRM ou do Bot.

## T044 — Revisão

### Padrões

| Item | Situação |
|---|---|
| Controllers finos, um command/query por endpoint | OK: `StaffEmpresasController` (desativar/reativar), `StaffLicencasController` (provisionar), `StaffOutboxController`, `ConfiguracaoController`. O 403 de produto alheio fica no controller (antes de ler), por depender do cliente do token |
| Fronteira entre módulos (Art. III) | OK, com teste de arquitetura: Gestao usa a Identidade só pela `ISessoesDaEmpresa` em `Application/Contratos` |
| Result em vez de exceção | OK: recusas viram 422/404 pelo catálogo; nenhuma exceção nova para fluxo esperado |
| Evento só no sucesso, na mesma transação | OK, com teste por handler (unitário: operação recusada não grava) e de integração (outbox na transação do command) |
| Migração aditiva + SQL idempotente | OK (acima) |
| Nenhum pacote novo (Art. IX) | OK |

### Spec

Todos os FR-001 a FR-022 têm teste ou documento correspondente (tabela de tarefas). Pontos conferidos à parte:

- **FR-010d (parâmetro de produto):** a regra está no caso de uso e testada; não há rota para definir parâmetro de produto (decisão [Lucas, 03/12], Q4), então em produção ela ainda não dispara.
- **FR-012:** `revogadoEm` é o mesmo instante (truncado) da revogação dos refresh tokens; um token emitido no mesmo segundo é aceito pelo produto. Isso inclui, em tese, um token **antigo** emitido no mesmo segundo da revogação: risco residual de até 1 s, aceito no contrato (o `iat` não tem fração).
- **FR-016:** licença cancelada recusa authorize e renovação (testes da 003 e `LicencaCanceladaTests`); suspensa ou vencida não bloqueia token, como pedido.

### Segurança (Art. XI)

| Item | Situação |
|---|---|
| Token de serviço | OK, com teste: só `client_credentials` dos clientes `crm-api`/`bot-api`, `aud = BACKOFFICE`, escopo `backoffice.configuracao`; cada cliente só lê o próprio produto (403); token de pessoa ou do staff → 403; sem token → 401 |
| Leitura de qualquer empresa pelo serviço | Por desenho: o token de serviço não tem empresa (spec, "Impacto em outras empresas"). O segredo do cliente de serviço dá acesso à configuração de todas as empresas daquele produto: tratar como segredo de alto valor (só em variável de ambiente, rotacionar se vazar) |
| Segredos dos destinos | OK: só configuração de ambiente; não aparecem no log nem no banco (conferido na T043) |
| Conteúdo dos eventos | OK: ids, códigos, nomes e datas; nenhum dado de pessoa (nem nome nem e-mail) no `AcessoRevogado` |
| Assinatura | OK, com teste: HMAC-SHA256 de `timestamp.corpo`, receptor confere em tempo constante; reenvio assina de novo com o segredo atual |
| Listagem de falhas | OK, com teste: nunca projeta o corpo do evento nem o conteúdo do e-mail (o e-mail pode ter link de convite) |
| Empresa desativada | OK, com teste: sessões de login encerradas e tokens revogados na mesma transação; `entrar` com a resposta única; renovação `invalid_grant`; registro `SessaoRevogada` com motivo `EmpresaDesativada` por acesso |
| Auditoria | OK: desativar/reativar empresa pelo interceptor; reprovisionar e reenvios por `IAuditoria`, com a quantidade no reenvio por destino |

### Testes

- Red de cada história registrado no `tasks.md` (US1–US6). Fase 9: T037–T039 são testes de contrato e de ponta a ponta sobre código já pronto; o `ProntoQuandoTests` falhou primeiro por um erro do próprio teste (código da empresa vazio), corrigido.
- Testes novos desta fase: `ContratoProdutosTests` (2), `ContratoEventosTests` (3), `ProntoQuandoTests` (1).

### Achados

- **Corrigido (doc, vindo da 003):** o `gerar-certificado` pela `dotnet run` sobe no perfil de desenvolvimento e aplica as migrações antes; sem o Postgres local, para com erro de conexão. A doc do Render agora mostra como desligar as migrações só para o comando (testado).
- **Menor:** `SessoesDaEmpresa` revoga autorizações e tokens acesso por acesso (duas chamadas por acesso). Sem efeito para o piloto; se uma empresa tiver centenas de acessos, trocar por uma revogação em lote.
- **Menor:** no passo 7 do roteiro, um `ConfiguracaoTenantAlterada` gravado logo antes do receptor passar a devolver 400 também foi a `Falhou`. É o comportamento esperado (o reenvio resolve), e mostra que o "reenviar todos do destino" é o caminho para o staff depois de um receptor fora do ar.

Nenhum achado bloqueante.
