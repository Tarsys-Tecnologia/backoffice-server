# ADR-0009: Serviços chamam o Backoffice e uns aos outros com client credentials

## Status
Proposta

## Data
2026-11-26

## Contexto
O CRM e o Bot leem a configuração da empresa no Backoffice. O spec do CRM (§6.1) previa uma "API key por serviço" e deixava o formato para quem implementasse. Com o OpenIddict no Backoffice, já existe um emissor de tokens para máquinas ([visão §7.4](../produto/visao-e-arquitetura.md)).

## Decisão
- **Produto chamando o Backoffice:** client credentials, uma credencial por produto (`crm-api`, `bot-api`), escopo `backoffice.configuracao`. Substitui a API key do spec do CRM. **[Proposta]**
- **Integração entre produtos de uma empresa** (ex.: o CRM daquela empresa chamando o Bot): client credentials, uma credencial por empresa e por produto, com escopo (ex.: `bot.integracao`). O token leva o `tenant_id` da empresa dona da credencial. **[Proposta, do pacote]**
- Os segredos dos clientes ficam em secret de ambiente, nunca no código nem em texto claro no banco (Art. XI).

## Alternativas consideradas
- **API key estática por serviço:** mais simples, mas não expira, não tem escopo e cria um segundo mecanismo de autenticação ao lado do OIDC.
- **mTLS entre serviços:** forte, mas pesado de operar numa VPS com Docker Compose.

## Consequências
- (+) Um só mecanismo de autenticação para pessoas e máquinas, com expiração e escopo.
- (−) Os produtos precisam obter e renovar o token antes de chamar o Backoffice.

## Artigos da constituição relacionados
Art. II, XI
