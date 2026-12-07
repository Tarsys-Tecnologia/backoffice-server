# Specification Quality Checklist: Modo suporte do staff

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-06
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs)
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No [NEEDS CLARIFICATION] markers remain (Q1–Q6 respondidas no G1, 06/12)
- [x] Requirements are testable and unambiguous
- [x] Success criteria are measurable
- [x] Success criteria are technology-agnostic (no implementation details)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows
- [x] Feature meets measurable outcomes defined in Success Criteria
- [x] No implementation details leak into specification

## Notes

- Rotas, parâmetros do authorize, claims e códigos de erro aparecem porque são o contrato com o painel do staff e com os produtos (padrão das specs 003, 004 e 005).
- G1 aprovado em 06/12 (Lucas: "as seis recomendadas").
- Analyze (06/12, antes do G2): as 25 FRs e os 6 SCs têm task (FR-019, sem expurgo, não exige código). Ajustes feitos:
  - FR-020 passou de "cada token de suporte emitido" para "cada entrada no produto (authorize de suporte) e cada recusa" (research R7: renovações não geram registro).
  - FR-014 "revogar os refresh tokens" é cumprido pela conferência da sessão a cada renovação (research R6), sem revogar no OpenIddict pelo `sub`, que derrubaria o painel do staff e as outras sessões dele.
  - T027 passou a cobrir a chave `X-Chave-Staff` na lista e na consulta (edge case da spec).
  - O vínculo sessão de suporte ↔ autorização OIDC ([Builder] na spec) ficou resolvido pela claim interna `suporte_sessao_id` (research R5).
