# Feature Specification: Cobrança e gateway de pagamento

**Feature Branch**: `008-cobranca-e-gateway`

**Created**: 2026-12-10

**Status**: Aprovada no G1 em 2026-12-10 (Lucas: "as nove recomendadas", Q1–Q9 A)

**Input**: User description: "Feature 008 do roadmap (docs/produto/roadmap-features.md): cobrança e gateway de pagamento. Entra: preço e faixas comerciais no plano; modelo híbrido do Bot (extras: número, módulo, usuários a mais); cobrança recorrente das licenças com gateway; inadimplência virando suspensão da licença que já existe; fluxos para o front. Escrever em português, decisões marcadas [Lucas], [Proposta] ou [Builder], perguntas abertas numeradas com recomendação; perguntar qual gateway usar."

## Contexto

Depois da 007, a licença diz **o quê** a empresa usa (plano, módulos, limites, sobrescrita, exceções), mas nada diz **quanto custa** nem se foi pago. Hoje a Tarsys cobra fora do sistema e o staff suspende a licença à mão.

Esta feature dá à licença o **quanto** e o **pago ou não**:

1. **Preço no plano**: cada plano ganha um preço mensal. Os planos já são as faixas comerciais (ex.: `BOT_INICIAL`, `BOT_PROFISSIONAL`, cada um com números, envios e usuários incluídos), então não há entidade de "faixa" separada. **[Proposta]**
2. **Extras (modelo híbrido do Bot)**: catálogo de preços por produto para o que passa do plano: unidade de limite acima do plano (número extra = `MaxInstancias`, usuário extra = `MaxUsuarios`, unidade extra = `MaxUnidades`, pacote de envios = `MaxMensagensMes`) e módulo ligado por exceção (Atendimento, Chatbot). O valor sai do que a 007 já guarda: a sobrescrita de limites e as exceções de módulo. **[Proposta, sobre o roadmap do Bot]**
3. **Fatura**: todo mês o Backoffice gera a fatura de cada licença paga: plano + extras, com vencimento. **[Proposta]**
4. **Pagamento pelo gateway**: a fatura tem um meio de pagamento do gateway (Pix na proposta); a confirmação chega pelo aviso (webhook) do gateway, assinado e idempotente. O staff também pode dar baixa manual (pagamento fora do gateway). **[Proposta]**
5. **Inadimplência**: fatura vencida há mais que a tolerância (parâmetro) **suspende** a licença, com o fluxo e o evento que já existem (somente leitura no produto); o pagamento reativa sozinho. Cancelar continua manual. **[Proposta, sobre a 007 e a visão §7.5]**

Quem usa: o staff (preços, extras, faturas, baixa manual, isenção) e o **Administrador** do cliente (vê e paga as faturas na área "Minha empresa"). Quem é afetado: os produtos, só pela suspensão e reativação que já recebem (`ConfiguracaoTenantAlterada`, `licenca.status`).

**Fora**: nota fiscal (visão §2, não-objetivo), cobrança por excedente de envios medido pelo Bot, self-service de contratação (o cliente escolher e trocar plano sozinho), cartão de crédito recorrente, multa e juros, cupons e descontos por regra.

## Clarifications

### Session 2026-12-10

Decisões já tomadas em documentos aprovados e só aplicadas aqui:

- Cobrança, gateway e nota fiscal ficam fora até depois do login; a 008 é a cobrança e o gateway. Nota fiscal continua fora. [Proposta, aceita em 26/11 — visão §2 e §13]
- Preço e faixas comerciais entram no plano com a cobrança. [Lucas, 07/12 — visão §8.1]
- Modelo do Bot: planos por faixa com números, envios/mês e usuários incluídos; número extra e módulos extras (Atendimento, Chatbot); **não cobrar por contato cadastrado**. O Bot mede números conectados, envios no mês, usuários e módulos ligados. [Lucas — roadmap do Bot]
- Limite de envios do mês: o Bot avisa em 80% e 100% e só bloqueia novos envios em ~120% (parâmetro). [Lucas — roadmap do Bot]. Por isso a 008 não cobra excedente de envios: o Bot bloqueia; o cliente sobe de plano ou compra pacote.
- Licença suspensa = somente leitura no produto; cancelada bloqueia. [Proposta — visão §7.5, ADR-0009 do CRM]
- CRM: cada unidade tem custo de infraestrutura e vai ser considerada na licença; o preço por unidade ainda não foi definido. [Lucas — visão do CRM]
- A mensalidade precisa ser baixa; a Tarsys ainda não tinha CNPJ quando a visão do CRM foi escrita. [Lucas — visão do CRM]. Isso pesa na escolha do gateway (Q1).
- Nenhum pacote NuGet novo sem aprovação (Art. IX): a integração com o gateway é por HTTP com o `HttpClient` do .NET, sem SDK. [Proposta]

Respostas do Lucas em 2026-12-10 ("as nove recomendadas"):

- Q1: Gateway? → A: **Mercado Pago, com Pix**. Conta (CPF ou CNPJ) e taxas conferidas pelo Lucas antes de contratar. [Lucas, 10/12] (FR-009–FR-013)
- Q2: Meios de pagamento? → A: só Pix na 008. [Lucas, 10/12] (FR-009)
- Q3: Sobrescrita "sem limite" sobre plano com limite? → A: não cobra extra e a prévia avisa; o staff resolve com isenção ou plano próprio. [Lucas, 10/12] (FR-003, FR-004)
- Q4: Trial para Ativa? → A: a primeira fatura nasce na ativação, vencendo em `cobranca.diasPrimeiroVencimento` (padrão 3), e o ciclo conta da ativação. [Lucas, 10/12] (FR-005, FR-006)
- Q5: Troca de plano ou de extras no meio do ciclo? → A: sem pró-rata; o novo valor vale na próxima fatura. [Lucas, 10/12] (FR-001, FR-006)
- Q6: Licença suspensa por inadimplência gera fatura? → A: não; ao pagar as vencidas volta a `Ativa` e o ciclo segue da data original; cancelar é manual. [Lucas, 10/12] (FR-016, FR-017)
- Q7: Quem vê e paga no cliente? → A: só o Administrador (escopo novo `backoffice.financeiro` no `conta-web`). [Lucas, 10/12] (FR-021)
- Q8: Documento da empresa? → A: CPF ou CNPJ válido exigido ao ativar uma licença com preço. [Lucas, 10/12] (FR-027)
- Q9: Fatura por licença ou por empresa? → A: uma fatura por licença. [Lucas, 10/12] (FR-006)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Staff define preços dos planos e dos extras (Priority: P1)

O staff põe o preço mensal em cada plano e cadastra, por produto, o preço dos extras: por unidade acima do plano de cada limite do catálogo e por módulo ligado por exceção.

**Why this priority**: sem preço não há fatura.

**Independent Test**: `BOT_INICIAL` com R$ 149,90; extra `MaxInstancias` a R$ 59,90 por número; módulo `BOT.ATENDIMENTO` a R$ 39,90. A licença Bot do piloto no `BOT_INICIAL` com `MaxInstancias = 2` (plano dá 1) e exceção ligando `BOT.ATENDIMENTO` mostra a prévia da mensalidade: 149,90 + 59,90 + 39,90 = R$ 249,70.

**Acceptance Scenarios**:

1. **Given** um plano sem preço, **When** o staff grava o preço mensal, **Then** a prévia de cada licença do plano passa a mostrar o valor; faturas já geradas não mudam.
2. **Given** a sobrescrita `MaxInstancias = 3` num plano que dá 1, **When** existe preço de extra para `MaxInstancias`, **Then** a prévia cobra 2 números extras; sem preço de extra, o excedente não é cobrado e a prévia avisa "extra sem preço".
3. **Given** uma sobrescrita **abaixo** do plano (ex.: `MaxUsuarios = 1` num plano de 2), **When** a prévia é calculada, **Then** não há desconto (só se cobra o que passa do plano) [Proposta].
4. **Given** uma exceção que **desliga** um módulo do plano, **When** a prévia é calculada, **Then** não há desconto [Proposta].
5. **Given** um preço negativo, sem centavos válidos ou em outra moeda, **When** o staff grava, **Then** `400 VALIDACAO`.

---

### User Story 2 - O Backoffice gera a fatura mensal de cada licença paga (Priority: P1)

Todo dia, um processo gera a fatura das licenças `Ativa` cujo ciclo vence nos próximos N dias (parâmetro), com os itens (plano e cada extra) congelados no momento da geração, e avisa o Administrador por e-mail.

**Why this priority**: é o centro da cobrança recorrente.

**Independent Test**: licença Ativa com vencimento no dia 15 e antecedência de 5 dias; no dia 10 o processo gera uma fatura `Aberta` com os itens da prévia, vencimento dia 15 e um e-mail ao Administrador; rodar de novo no mesmo dia não gera outra.

**Acceptance Scenarios**:

1. **Given** uma licença `Ativa` com preço, **When** chega a data de geração do ciclo, **Then** nasce **uma** fatura `Aberta` do ciclo, com itens, total e vencimento, e o e-mail "fatura disponível" entra na fila.
2. **Given** a mesma licença e o mesmo ciclo, **When** o processo roda de novo (ou em duas instâncias ao mesmo tempo), **Then** não nasce segunda fatura.
3. **Given** uma licença `Trial`, `Suspensa` ou `Cancelada`, **When** o processo roda, **Then** não gera fatura para ela [Lucas, 10/12, Q6].
4. **Given** uma licença com total zero (plano sem preço, isenção), **When** o processo roda, **Then** não gera fatura [Proposta].
5. **Given** o staff mudou o plano ou um preço depois da geração, **When** alguém lê a fatura, **Then** ela continua com os itens congelados; a mudança vale no próximo ciclo (sem pró-rata) [Lucas, 10/12, Q5].

---

### User Story 3 - O Administrador paga pelo gateway e a licença segue ativa (Priority: P1)

O Administrador vê as faturas na área "Minha empresa", abre uma `Aberta` e recebe o meio de pagamento do gateway (QR e copia-e-cola do Pix). Quando o gateway avisa o pagamento, a fatura vira `Paga`; se a licença estava suspensa por atraso, ela volta a `Ativa`.

**Why this priority**: sem pagamento confirmado, a inadimplência suspenderia todos.

**Independent Test**: com o gateway simulado, o Administrador pede o Pix da fatura; o simulador envia o aviso de pagamento assinado; a fatura fica `Paga`, o Administrador recebe o e-mail de confirmação e um segundo aviso igual não muda nada.

**Acceptance Scenarios**:

1. **Given** uma fatura `Aberta`, **When** o Administrador pede para pagar, **Then** recebe a cobrança do gateway (QR, copia-e-cola, validade); pedir de novo devolve a mesma cobrança enquanto válida.
2. **Given** o aviso do gateway com assinatura válida e valor igual ao total, **When** chega, **Then** a fatura vira `Paga` com a data e o id do pagamento no gateway, e o e-mail "pagamento confirmado" entra na fila.
3. **Given** o mesmo aviso repetido, **When** chega, **Then** responde sucesso e não muda nada (idempotente).
4. **Given** assinatura inválida, fatura desconhecida ou valor diferente do total, **When** o aviso chega, **Then** nada muda, o caso fica no log com o `correlationId` e, no valor diferente, a fatura fica marcada para o staff conferir [Proposta].
5. **Given** a licença suspensa **por inadimplência** e esta é a única fatura vencida, **When** a fatura vira `Paga`, **Then** a licença volta a `Ativa` e o produto recebe `ConfiguracaoTenantAlterada`; licença suspensa **pelo staff** por outro motivo não volta sozinha.
6. **Given** um Gerente ou Colaborador, **When** tenta ver ou pagar faturas, **Then** `403 PROIBIDO` (só o Administrador) [Lucas, 10/12, Q7]; faturas de outra empresa → `404`.

---

### User Story 4 - Inadimplência suspende a licença (Priority: P1)

Fatura vencida há mais que a tolerância (parâmetro, ex.: 7 dias) suspende a licença. Antes, o Administrador recebe lembretes por e-mail.

**Why this priority**: é a regra que torna a cobrança efetiva sem trabalho manual do staff.

**Independent Test**: fatura com vencimento dia 15 e tolerância 7; dia 16 e dia 20 saem lembretes; dia 23 a licença vira `Suspensa` com motivo `Inadimplencia`, o produto recebe o evento e lê `licenca.status = Suspensa`.

**Acceptance Scenarios**:

1. **Given** uma fatura `Aberta` que passou do vencimento, **When** o processo diário roda, **Then** ela vira `Vencida` e sai o lembrete; nada muda na licença ainda.
2. **Given** uma fatura `Vencida` há mais que `cobranca.toleranciaDias`, **When** o processo roda, **Then** a licença vira `Suspensa` com motivo `Inadimplencia`, auditada como ação do sistema, e o produto recebe `ConfiguracaoTenantAlterada`.
3. **Given** a licença já `Suspensa` ou `Cancelada`, **When** o processo roda, **Then** não muda nada.
4. **Given** o staff concedeu prorrogação na fatura (nova data), **When** o processo roda, **Then** conta a tolerância a partir da nova data.
5. **Given** um erro do gateway ou do e-mail, **When** o processo roda, **Then** a suspensão não depende deles (só do vencimento e da baixa).

---

### User Story 5 - Staff acompanha e corrige a cobrança (Priority: P2)

O staff lista faturas (por empresa, produto, situação, período), vê os itens, dá baixa manual (com forma e observação), prorroga o vencimento, cancela uma fatura gerada por engano e marca uma licença como isenta (piloto, cortesia).

**Why this priority**: os casos fora do caminho feliz (Pix pago em outra conta, piloto gratuito) aparecem desde o primeiro mês, mas o fluxo automático vem primeiro.

**Independent Test**: dar baixa manual numa fatura `Vencida` com licença suspensa por inadimplência: a fatura vira `Paga` (forma `Manual`), a licença volta a `Ativa`, tudo auditado.

**Acceptance Scenarios**:

1. **Given** uma fatura `Aberta` ou `Vencida`, **When** o staff dá baixa manual, **Then** ela vira `Paga` com forma `Manual`, observação obrigatória e o staff na auditoria; a cobrança aberta no gateway é cancelada quando o gateway permitir.
2. **Given** uma fatura `Paga`, **When** o staff tenta dar baixa, prorrogar ou cancelar, **Then** `409 CONFLITO`.
3. **Given** uma licença marcada `Isenta` (com motivo e até quando), **When** o processo roda, **Then** não gera fatura para ela até a data.
4. **Given** uma fatura cancelada pelo staff, **When** o processo roda, **Then** não gera outra para o mesmo ciclo (o staff gera de novo à mão, se precisar) [Proposta].

---

### Edge Cases

- Licença criada no meio do mês: o primeiro ciclo começa na ativação; vencimento no mesmo dia dos meses seguintes (dia 29–31 vira o último dia do mês). [Proposta]
- `Trial` que vira `Ativa`: a primeira fatura é gerada na ativação, com vencimento em `cobranca.diasPrimeiroVencimento` (parâmetro, padrão 3). [Lucas, 10/12, Q4]
- Troca de plano no meio do ciclo: o novo preço vale na próxima fatura (sem pró-rata) [Lucas, 10/12, Q5]; os módulos e limites mudam na hora, como na 007.
- Licença cancelada com fatura `Aberta` ou `Vencida`: a fatura continua devida (o staff pode cancelá-la); nenhuma nova é gerada.
- Empresa desativada: não gera fatura; as em aberto ficam para o staff decidir.
- Gateway fora do ar ao pedir o Pix: `503` com mensagem para tentar depois; a fatura não muda. O aviso de pagamento que falhar do lado do gateway é reenviado por ele; a conciliação diária (consulta das cobranças abertas no gateway) pega o que se perder. [Proposta]
- Pix pago depois de a cobrança expirar: o gateway avisa normalmente; vale a fatura. [Builder: conferir no gateway escolhido]
- Duas instâncias da API rodando o processo diário: trava no banco por ciclo (como a trava de limite da 007), um só gera.
- Fuso: datas de vencimento e de corte no fuso da empresa (`Empresa.FusoHorario`), não em UTC. [Proposta]
- Documento (CPF/CNPJ) vazio na empresa: ativar licença com preço exige documento válido (FR-027) [Lucas, 10/12, Q8].

## Requirements *(mandatory)*

### Functional Requirements

**Preços**

- **FR-001**: O plano MUST ter preço mensal opcional em BRL (centavos, ≥ 0). Sem preço = licenças dele não geram fatura. Alterar o preço vale para a próxima fatura de cada licença, nunca para faturas já geradas.
- **FR-002**: O staff MUST manter, por produto, o catálogo de extras: preço por unidade acima do plano para cada limite do catálogo da 007 (`MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`) e preço por módulo ligado por exceção. Extra sem preço = não cobrado.
- **FR-003**: A mensalidade de uma licença MUST ser: preço do plano + Σ (excedente da sobrescrita sobre o plano × preço do extra do limite) + Σ (preço dos módulos ligados por exceção). Sobrescrita abaixo do plano e exceção que desliga **não** geram desconto. Sobrescrita "sem limite" sobre plano com limite **não** gera extra; a prévia avisa [Lucas, 10/12, Q3].
- **FR-004**: A API do staff MUST mostrar a prévia da mensalidade de uma licença (itens e total), com aviso para excedente sem preço.

**Ciclo e fatura**

- **FR-005**: Cada licença `Ativa` não isenta, com mensalidade > 0, MUST ter ciclo mensal com dia de vencimento = dia da ativação (29–31 → último dia do mês), no fuso da empresa. Na ativação (inclusive de `Trial`), a primeira fatura nasce na hora, vencendo em `cobranca.diasPrimeiroVencimento` [Lucas, 10/12, Q4].
- **FR-006**: Um processo diário MUST gerar a fatura do próximo ciclo `cobranca.antecedenciaDias` (parâmetro, padrão 5) antes do vencimento, com itens congelados (descrição, quantidade, preço unitário, total), total e vencimento; no máximo **uma** fatura por licença e ciclo, garantido no banco. Uma fatura é sempre de **uma** licença [Lucas, 10/12, Q9]; mudança de preço, plano ou extras vale na próxima geração, sem pró-rata [Lucas, 10/12, Q5].
- **FR-007**: Situações da fatura MUST ser `Aberta → Paga | Vencida | Cancelada` e `Vencida → Paga | Cancelada`; `Paga` e `Cancelada` são finais.
- **FR-008**: A geração MUST pôr na fila o e-mail "fatura disponível" ao Administrador (ou Administradores) ativos da empresa com e-mail.

**Pagamento**

- **FR-009**: O Administrador MUST poder pedir o meio de pagamento de uma fatura `Aberta` ou `Vencida`; o Backoffice cria (ou reaproveita, se válida) a cobrança Pix no Mercado Pago e devolve os dados para pagar (QR em imagem, copia-e-cola, validade). Só Pix na 008 [Lucas, 10/12, Q1, Q2].
- **FR-010**: O Backoffice MUST receber o aviso de pagamento do gateway num endpoint próprio, validar a autenticidade conforme o gateway, consultar o pagamento no gateway antes de dar baixa, e ser idempotente pelo id do pagamento.
- **FR-011**: Pagamento confirmado com valor igual ao total MUST mudar a fatura para `Paga` (data, id no gateway, forma) e pôr na fila o e-mail "pagamento confirmado". Valor diferente: não dá baixa e marca a fatura para conferência do staff.
- **FR-012**: Um processo de conciliação MUST consultar no gateway as cobranças abertas (diário) e dar baixa no que foi pago e não avisado.
- **FR-013**: A credencial do gateway e o segredo de assinatura do aviso MUST vir de configuração de ambiente (nunca do banco, nunca no log), como os destinos de webhook da 004.

**Inadimplência**

- **FR-014**: O processo diário MUST marcar `Vencida` a fatura `Aberta` após o vencimento e pôr na fila lembretes em D+1 e D+`cobranca.lembreteDias` (parâmetro) [Proposta].
- **FR-015**: Fatura `Vencida` há mais que `cobranca.toleranciaDias` (parâmetro do Sistema, padrão 7, sobrescrevível por Empresa) MUST suspender a licença com motivo `Inadimplencia`, pelo mesmo caminho da suspensão do staff (evento `ConfiguracaoTenantAlterada`, auditoria como ação do sistema).
- **FR-016**: Quando a licença suspensa por `Inadimplencia` não tiver mais faturas `Vencida`, ela MUST voltar a `Ativa` sozinha, com evento. Suspensão pelo staff (outro motivo) só volta pelo staff.
- **FR-017**: Licença `Suspensa` MUST NOT gerar fatura nova; ao voltar a `Ativa`, o ciclo segue da data original. Cancelar a licença por inadimplência MUST continuar manual [Lucas, 10/12, Q6].

**Staff**

- **FR-018**: O staff MUST listar faturas com filtros (empresa, produto, situação, período de vencimento) e paginação; ler uma fatura com itens, cobranças e pagamentos.
- **FR-019**: O staff MUST poder dar baixa manual (forma, data, observação obrigatória), prorrogar o vencimento (nova data futura, motivo) e cancelar (motivo) faturas não finais; nas finais → `409 CONFLITO`.
- **FR-020**: O staff MUST poder marcar a licença como isenta (motivo, até quando opcional) e remover a isenção.

**Área "Minha empresa"**

- **FR-021**: Só o Administrador [Lucas, 10/12, Q7], com o escopo novo `backoffice.financeiro` do `conta-web`, MUST listar as faturas da própria empresa (todas as licenças), ler uma fatura e pedir o meio de pagamento; outros cargos → `403`; fatura de outra empresa → `404` (Art. II).
- **FR-022**: A resposta da empresa (`GET /api/v1/empresa`) MUST indicar, por produto, se há fatura vencida e a data da suspensão prevista, para o front mostrar o aviso [Proposta].

**Erros, contrato e testes**

- **FR-023**: Pedir pagamento de fatura final → `409 CONFLITO`; gateway indisponível → `503` com código novo `GATEWAY_INDISPONIVEL` [Proposta]; demais erros nos códigos de sempre.
- **FR-024**: Os endpoints novos MUST estar no OpenAPI com testes de contrato (padrão da 004–007) e os fluxos em `docs/front/`.
- **FR-025**: Todas as alterações MUST ser auditadas (preço, extra, fatura, baixa, prorrogação, cancelamento, isenção, suspensão e reativação automáticas).
- **FR-027**: Ativar uma licença com mensalidade > 0 (criar como `Ativa`, ou passar de `Trial` a `Ativa`) MUST exigir `Empresa.Documento` com CPF ou CNPJ válido; sem ele → `422 REGRA_NEGOCIO` com o campo `documento` [Lucas, 10/12, Q8].
- **FR-026 (Pronto quando)**: Teste automatizado de ponta a ponta com o gateway simulado: o staff põe preço em `BOT_INICIAL` e no extra `MaxInstancias`; a licença Bot do piloto (com um número extra) gera a fatura do ciclo com dois itens; o Administrador pede o Pix e o simulador avisa o pagamento → fatura `Paga`. Em outra empresa, a fatura vence, passa a tolerância e a licença fica `Suspensa` (o receptor do Bot recebe `ConfiguracaoTenantAlterada` e a configuração mostra `Suspensa`); a baixa manual do staff a reativa.

### Key Entities

- **Plano** (alterado, 007): ganha `PrecoMensal` (centavos, opcional).
- **PrecoExtra** (novo): produto, tipo (`Limite` com a chave do catálogo ou `Modulo` com o código), preço por unidade.
- **Licenca** (alterada): ganha dia de vencimento, próximo vencimento, isenção (motivo, até) e motivo da suspensão (`Staff | Inadimplencia`).
- **Fatura** (nova): empresa, licença, ciclo (início e fim), vencimento, situação, total, marcações (conferência), datas.
- **ItemFatura** (novo): fatura, tipo (`Plano | Extra`), descrição, quantidade, preço unitário, total.
- **Cobranca** (nova): fatura, provedor, id no gateway, meio (Pix), dados para pagar, validade, situação.
- **Pagamento** (novo): fatura, forma (`Gateway | Manual`), id no gateway, valor, data, quem deu baixa (manual).

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [008 — Cobrança e gateway](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Gestao (preços, ciclo, fatura, cobrança, pagamento, suspensão automática). Identidade só para a autorização da "Minha empresa" (Administrador). Comum: e-mails pela fila, eventos pela outbox, auditoria. **Infrastructure**: adaptador do gateway (porta na Application) e processos diários no worker.
- **Quem usa**: staff (preços, faturas, baixas, isenções); Administrador (faturas e pagamento).
- **Parâmetros novos** (`BACKOFFICE.COBRANCA`, escopos Sistema e Empresa, só o staff altera): `cobranca.antecedenciaDias` (5), `cobranca.toleranciaDias` (7), `cobranca.lembreteDias` (3), `cobranca.diasPrimeiroVencimento` (3) [Proposta; o 3 é do Lucas, 10/12, Q4]
- **Contratos com os produtos** (`docs/contratos/`): **sem mudança**. Os produtos só veem a suspensão e a reativação, pelo `licenca.status` e pelo `ConfiguracaoTenantAlterada` que já existem. Avisar CRM e Bot: não é necessário (opcional: mostrar "licença suspensa por pendência financeira" se quiserem distinguir o motivo — exigiria campo novo na configuração, fora desta feature).
- **Contrato novo de entrada**: o aviso do gateway (formato do gateway escolhido), documentado em `docs/contratos/`.
- **Impacto em outras empresas**: alterar preço de plano ou extra muda a próxima fatura de todas as licenças dele (de propósito); faturas e pagamentos são por empresa. Testes de isolamento na "Minha empresa".
- **Serve para todos os clientes e produtos?** Sim: preço e extras são catálogo, nunca preço por cliente no código; desconto de um cliente específico = isenção ou plano próprio (Art. I).
- **Segurança e LGPD**: nenhum dado de cartão passa pelo Backoffice (Pix na proposta). Dados do pagador (nome, CPF/CNPJ) vão ao gateway só no que ele exigir. Credenciais do gateway por ambiente. O endpoint do aviso é público, mas autenticado pela assinatura do gateway e conferido por consulta ao gateway antes da baixa.
- **Dependência externa nova**: conta no gateway (homologação e produção) e as credenciais — com o Lucas. Nenhum pacote NuGet (HTTP direto).

## Fluxos para o front *(mandatory)*

Painel do staff e área "Minha empresa" (fronts em outros projetos). Os arquivos serão escritos na implementação; esta tabela diz o que muda:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Preços e extras | `18-staff-precos-e-extras.md` | novo | Preço mensal no plano; catálogo de extras por produto (limites e módulos) |
| Faturas (staff) | `19-staff-faturas.md` | novo | Lista com filtros, detalhe com itens e pagamentos, baixa manual, prorrogar, cancelar, conferência de valor divergente |
| Licenças | `12-staff-licencas.md` | alterado | Prévia da mensalidade, próximo vencimento, isenção, motivo da suspensão (`Inadimplencia` volta sozinha) |
| Planos | `16-staff-planos-e-modulos.md` | alterado | Campo de preço mensal |
| Faturas (Minha empresa) | `20-minha-empresa-faturas.md` | novo | Lista e detalhe das faturas, "Pagar com Pix" (QR, copia-e-cola, validade, aguardando confirmação), avisos de vencida e suspensão prevista |
| Minha empresa | `09-minha-empresa-gestao-de-acessos.md` | alterado | Aviso de fatura vencida e da data de suspensão (FR-022) |
| Referência comum | `00-referencia-comum.md` | alterado | `GATEWAY_INDISPONIVEL` |
| Índice | `README.md` | alterado | Inclui 18, 19 e 20 |

- **Detalhes ainda abertos para o front**: como mostrar "aguardando confirmação" depois do Pix (consultar a fatura a cada N segundos é a proposta); textos dos e-mails.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O "Pronto quando" passa num teste automatizado de ponta a ponta com o gateway simulado (FR-026).
- **SC-002**: Nunca duas faturas para a mesma licença e ciclo, nem com o processo rodando duas vezes ou em paralelo (teste de concorrência).
- **SC-003**: Todo aviso de pagamento é idempotente e nenhum aviso sem autenticidade válida muda uma fatura (testes de repetição, assinatura inválida e valor divergente).
- **SC-004**: Uma licença em dia nunca é suspensa e uma suspensa por inadimplência volta a `Ativa` no mesmo processamento da baixa (testes de borda da tolerância, no fuso da empresa).
- **SC-005**: A 001–007 não regride: a suíte inteira continua verde.
- **SC-006**: Os fluxos 18, 19 e 20 e as alterações de 09, 12 e 16 permitem implementar o painel e a área "Minha empresa" sem consultar o código.

## Assumptions

- Base da 001 a 007 na `main` (be4c638): planos, sobrescrita e exceções (007), suspensão e reativação de licença com evento (002/004), fila de e-mail e outbox (001), parâmetros com escopo Sistema e Empresa (001), trava no banco (007).
- Mercado Pago com Pix, aviso por webhook e API de consulta, acessível por HTTP sem SDK [Lucas, 10/12, Q1]. A conta e as credenciais de homologação e produção vêm do Lucas.
- Cobrança em BRL, mensal. Sem anual, sem moeda estrangeira.
- O Administrador do cliente tem e-mail (convite da 003); Colaborador sem e-mail não recebe cobrança.
- A chave provisória do staff continua valendo fora de produção para as rotas novas do staff, como nas 002–007.

## Perguntas abertas

Nenhuma. As Q1–Q9 foram respondidas no G1 (ver Clarifications).
