# Quickstart: Login único (003)

Pré-requisitos: os da [001](../001-fundacao/quickstart.md) e da [002](../002-cadastro-minimo-staff/quickstart.md) (SDK 10.0.404, Docker, `docker compose up -d` com Postgres e Mailpit, connection string em User Secrets). E-mails de teste em http://localhost:8025.

## Primeiro staff (uma vez por ambiente)

```powershell
dotnet run --project src/Tarsys.Backoffice.Api -- criar-staff --nome "Lucas" --usuario "lucas" --email "<seu e-mail de teste>"
```

Esperado: "Convite enviado"; rodar de novo com um staff ativo → recusa. O link do convite chega no Mailpit.

## Cenário do "Pronto quando" (SC-001 a SC-004)

Contratos: [autenticacao-api](contracts/autenticacao-api.openapi.yaml), [staff-acessos-api](contracts/staff-acessos-api.openapi.yaml), [oidc](contracts/oidc.md).

1. Staff aceita o convite (`/convite`, `/ativar`) e entra pelo cliente `backoffice-web`: `entrar` → etapa `CodigoEmail` → código do Mailpit → `Concluido` → authorize → token com `aud = BACKOFFICE`, `cargo = StaffTarsys`, `amr = ["pwd","otp"]`.
2. Com esse token, cria a empresa do piloto (002), licença `Trial` no CRM, e o administrador (`POST /empresas/{id}/acessos`, cargo `Administrador`) → convite no Mailpit.
3. Cria um colaborador sem e-mail com o CRM liberado e gera a senha provisória.
4. Colaborador: authorize `crm-web` → `entrar` → etapa `TrocarSenha` → troca → `Concluido` → token do CRM. **Validar o token só com o JWKS** (`/.well-known/jwks`): assinatura, `iss`, `aud = CRM`, `tenant_id`, `cargo = Colaborador`, `unidades`.
5. Administrador aceita o convite e entra: passa pelo código do e-mail; token com `amr = ["pwd","otp"]`.
6. Staff desativa o colaborador → próximo `entrar` → `CREDENCIAIS_INVALIDAS`; renovação do token dele → `invalid_grant`.
7. Com `auth.sessao.colaborador.ociosoMinutos` reduzido para a empresa (pelo staff), esperar passar e renovar → `invalid_grant`.
8. Sair por `/connect/logout` no CRM → renovação no Bot da mesma sessão recusada.
9. Errar a senha 5 vezes → bloqueio com `CREDENCIAIS_INVALIDAS` mesmo com a senha certa; e-mail de aviso no Mailpit.
10. Disparar `entrar` acima do limite por IP → 429 `MUITAS_TENTATIVAS` com `Retry-After`.
11. Conferir `identidade."RegistroAutenticacao"`: eventos dos passos acima, sem senha nem código.

## Homologação (Staging)

- Secrets novos no Render: `Oidc__Emissor`, `Oidc__Certificados__Assinatura__0` (+ senha), `Oidc__Certificados__Criptografia__0` (+ senha), `DataProtection__Certificado` (+ senha), `Login__UrlFront`, `Oidc__Clientes__*` (redirecionamentos e origens), segredos de `crm-api` e `bot-api`. Gerar cada certificado com `gerar-certificado` (research R9).
- Rodar `criar-staff` pelo shell do serviço.
- Front de login em outra origem: configuração 1 ou 2 de `docs/front/00-referencia-comum.md` §2.2.

## Testes automatizados

```powershell
dotnet test --solution Tarsys.Backoffice.sln
```

Cobrem: domínio (pessoa, acesso, sessão, código, tokens de uso único, política de senha), handlers, fluxo OIDC completo com PKCE e validação só pelo JWKS, ocioso e máximo com relógio controlado, logout de todos os produtos, mensagem única e tempo, bloqueio, rate limiting, CSRF, cookies por ambiente (Production não abre), nada sensível em log/auditoria/registro, chave do staff só fora de Production, persistência das chaves entre reinícios, rotas contra os contratos.
