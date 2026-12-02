# ADR-0014: Do ASP.NET Core Identity, só o hash e a validação de senha (sem `UserManager` nem as tabelas do Identity)

## Status
Aceita

## Data
2026-12-02

## Contexto
A ADR-0002 decidiu "ASP.NET Core Identity guarda a pessoa, o hash da senha e o bloqueio". Ao planejar a spec 003 ([research R2](../../specs/003-login-unico/research.md)), três conflitos apareceram:

1. O `UserManager` grava sozinho no banco (`SaveChanges`) e quebraria a transação única do request, que junta auditoria e outbox (`UnidadeDeTrabalho`, feature 001).
2. As regras do Backoffice não são as do Identity: bloqueio e validades por **parâmetro** e por empresa (ADR-0010), código do e-mail **por acesso** (ADR-0006), convite e redefinição a partir do acesso (código da empresa + usuário), nunca por e-mail (ADR-0005).
3. `Pessoa : IdentityUser` levaria o Identity para o projeto de domínio, que não depende de nada.

## Decisão
- Do ASP.NET Core Identity, o Backoffice usa o **`PasswordHasher`** (PBKDF2, formato V3, com rehash quando o formato evoluir). Ele vem no framework compartilhado do ASP.NET Core, sem pacote novo, atrás da porta `IHashSenha` (adaptador na API). **[Lucas, G2 da 003, 02/12]**
- Pessoa, bloqueio, 2FA por e-mail, convite e redefinição são entidades e regras próprias do módulo Identidade (`Pessoa`, `Acesso`, `CodigoVerificacao`, `TokenUsoUnico`), gravadas na transação do request.
- **OpenIddict** continua o servidor OIDC (ADR-0002, sem mudança).

## Alternativas consideradas
- **Identity completo** (`IdentityUser<Guid>`, `UserOnlyStore` com `AutoSaveChanges = false`, tabelas `AspNetUsers`...): funciona, mas exige contornar o bloqueio e o 2FA do Identity, duplica `Pessoa` ↔ `IdentityUser` ou leva o Identity ao domínio, e cria tabelas sem uso.
- **Hash próprio:** reinventar o PBKDF2 sem ganho; recusado.

## Consequências
- (+) Uma transação por request, domínio sem dependência, regras de bloqueio e 2FA exatamente as da visão.
- (+) A senha fica com o mesmo hash que o Identity usaria.
- (−) O Backoffice mantém o próprio fluxo de bloqueio, confirmação de e-mail e tokens de uso único, coberto por testes (Art. VI) e pela revisão de segurança da 003.

## Artigos da constituição relacionados
Art. III, VI, IX, XI

Altera: [ADR-0002](0002-login-unico-com-identity-e-openiddict.md) (parte "Identity guarda a pessoa e o bloqueio").
