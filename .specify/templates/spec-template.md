# Feature Specification: [FEATURE NAME]

**Feature Branch**: `[###-feature-name]`

**Created**: [DATE]

**Status**: Draft

**Input**: User description: "$ARGUMENTS"

## User Scenarios & Testing *(mandatory)*

<!--
  IMPORTANT: User stories should be PRIORITIZED as user journeys ordered by importance.
  Each user story/journey must be INDEPENDENTLY TESTABLE - meaning if you implement just ONE of them,
  you should still have a viable MVP (Minimum Viable Product) that delivers value.

  Assign priorities (P1, P2, P3, etc.) to each story, where P1 is the most critical.
  Think of each story as a standalone slice of functionality that can be:
  - Developed independently
  - Tested independently
  - Deployed independently
  - Demonstrated to users independently
-->

### User Story 1 - [Brief Title] (Priority: P1)

[Describe this user journey in plain language]

**Why this priority**: [Explain the value and why it has this priority level]

**Independent Test**: [Describe how this can be tested independently - e.g., "Can be fully tested by [specific action] and delivers [specific value]"]

**Acceptance Scenarios**:

1. **Given** [initial state], **When** [action], **Then** [expected outcome]
2. **Given** [initial state], **When** [action], **Then** [expected outcome]

---

### User Story 2 - [Brief Title] (Priority: P2)

[Describe this user journey in plain language]

**Why this priority**: [Explain the value and why it has this priority level]

**Independent Test**: [Describe how this can be tested independently]

**Acceptance Scenarios**:

1. **Given** [initial state], **When** [action], **Then** [expected outcome]

---

### User Story 3 - [Brief Title] (Priority: P3)

[Describe this user journey in plain language]

**Why this priority**: [Explain the value and why it has this priority level]

**Independent Test**: [Describe how this can be tested independently]

**Acceptance Scenarios**:

1. **Given** [initial state], **When** [action], **Then** [expected outcome]

---

[Add more user stories as needed, each with an assigned priority]

### Edge Cases

<!--
  ACTION REQUIRED: The content in this section represents placeholders.
  Fill them out with the right edge cases.
-->

- What happens when [boundary condition]?
- How does system handle [error scenario]?

## Requirements *(mandatory)*

<!--
  ACTION REQUIRED: The content in this section represents placeholders.
  Fill them out with the right functional requirements.
-->

### Functional Requirements

- **FR-001**: System MUST [specific capability, e.g., "allow users to create accounts"]
- **FR-002**: System MUST [specific capability, e.g., "validate email addresses"]
- **FR-003**: Users MUST be able to [key interaction, e.g., "reset their password"]
- **FR-004**: System MUST [data requirement, e.g., "persist user preferences"]
- **FR-005**: System MUST [behavior, e.g., "log all security events"]

*Example of marking unclear requirements:*

- **FR-006**: System MUST authenticate users via [NEEDS CLARIFICATION: auth method not specified - email/password, SSO, OAuth?]
- **FR-007**: System MUST retain user data for [NEEDS CLARIFICATION: retention period not specified]

### Key Entities *(include if feature involves data)*

- **[Entity 1]**: [What it represents, key attributes without implementation]
- **[Entity 2]**: [What it represents, relationships to other entities]

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

<!-- Preenchimento obrigatório neste projeto (constituição Art. I, II, III, IV, VII, XI). -->

- **Feature do roadmap**: [NNN — link para docs/produto/roadmap-features.md]
- **Módulo(s) afetado(s)**: [Identidade / Gestao / Comum]. Algo cruza a fronteira entre módulos? [não / sim: por qual contrato interno]
- **Quem usa**: [staff Tarsys / Administrador / Gerente / Colaborador / serviço (CRM, Bot) / front de login]
- **Parâmetros novos**:

  | Chave | Tipo | Padrão (preserva comportamento) | Mín–máx | Escopos | Quem altera |
  |---|---|---|---|---|---|

- **Contratos com os produtos** (`docs/contratos/`): [claims do token, configuração, eventos (nome + versão), códigos de erro — ou "nenhum"]. Avisar CRM e Bot? [sim/não]
- **Impacto em outras empresas**: deve ser **nenhum**. Explique por que empresas que não usam o recurso não percebem diferença.
- **Serve para todos os clientes e produtos?** [sim — por quê] (Art. I)
- **Segurança e LGPD**: [dados pessoais novos; o que é sensível (senha, código, token, segredo) e como fica fora de log e texto claro; o que entra no registro de autenticação e na auditoria] (Art. XI)

## Fluxos para o front *(mandatory)*

<!--
  Constituição Art. VII. Back e front são projetos separados: o front implementa só pelo que está em docs/front/.
  Liste todo fluxo que esta feature cria ou muda. Se nenhum front é afetado, escreva "Nenhum" e explique.
  O arquivo do fluxo é atualizado NO MESMO PR que o código, com o nível de detalhe do Art. VII:
  método + URL + headers; schema completo de pedido e resposta (tipo, obrigatório, formato, validação, exemplo);
  cookies e CORS; OIDC quando houver; claims usadas; tempos com nome do parâmetro; cada erro com HTTP,
  ProblemDetails de exemplo e comportamento da tela; limites e Retry-After; diagrama de sequência (mermaid);
  estados da tela. O comum fica em docs/front/00-referencia-comum.md.
-->

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| [nome] | [NN-nome.md] | [novo/alterado] | [endpoints, campos, erros, telas] |

- **Detalhes ainda abertos para o front**: [marcados como [Proposta] ou [Spec NNN] no arquivo do fluxo, ou "nenhum"]

## Success Criteria *(mandatory)*

<!--
  ACTION REQUIRED: Define measurable success criteria.
  These must be technology-agnostic and measurable.
-->

### Measurable Outcomes

- **SC-001**: [Measurable metric, e.g., "Users can complete account creation in under 2 minutes"]
- **SC-002**: [Measurable metric, e.g., "System handles 1000 concurrent users without degradation"]
- **SC-003**: [User satisfaction metric, e.g., "90% of users successfully complete primary task on first attempt"]
- **SC-004**: [Business metric, e.g., "Reduce support tickets related to [X] by 50%"]

## Assumptions

<!--
  ACTION REQUIRED: The content in this section represents placeholders.
  Fill them out with the right assumptions based on reasonable defaults
  chosen when the feature description did not specify certain details.
-->

- [Assumption about target users, e.g., "Users have stable internet connectivity"]
- [Assumption about scope boundaries, e.g., "Mobile support is out of scope for v1"]
- [Assumption about data/environment, e.g., "Existing authentication system will be reused"]
- [Dependency on existing system/service, e.g., "Requires access to the existing user profile API"]
