# ADR-0002: Login único próprio com ASP.NET Core Identity + OpenIddict

## Status
Aceita. Parte do Identity alterada pela [ADR-0014](0014-hash-do-identity-sem-usermanager.md) (02/12): do Identity, só o hash de senha.

## Data
2026-11-26

## Contexto
Uma pessoa precisa entrar uma vez e usar o CRM e o Bot com o mesmo acesso, e os produtos não podem guardar senha. O formato de login da Tarsys (código da empresa + usuário + senha) não é o padrão dos provedores prontos, e a hospedagem precisa ser barata ([visão §1, §2 e §4.1](../produto/visao-e-arquitetura.md)).

## Decisão
- O login único é um serviço próprio em .NET, dentro do Backoffice, como o módulo Identidade (ADR-0001). **[Lucas + sócio, 25/11]**
- **ASP.NET Core Identity** guarda a pessoa, o hash da senha e o bloqueio. **OpenIddict** é o servidor OpenID Connect / OAuth 2.0 que emite os tokens. **[Lucas]**
- Os dois pacotes já estão aprovados (Art. IX). **[Lucas]**
- Sem login social (Google etc.) e sem cadastro self-service no MVP. **[Lucas]**

## Alternativas consideradas
- **Keycloak ou outro provedor pronto:** mais um serviço para operar na VPS, e o formato "código da empresa" exige customização dele.
- **Serviço pago (Auth0, Entra ID):** nada para manter, mas cobra por usuário ativo, o que não cabe na mensalidade baixa dos clientes.

## Consequências
- (+) Mesmo stack dos produtos, sem custo por usuário, controle total do formato de login e das regras de sessão.
- (−) A Tarsys mantém código de segurança. Compensado pelas regras de segurança da constituição (Art. XI), pelos testes de integração do fluxo completo (Art. VI) e pela revisão com checklist de segurança.

## Artigos da constituição relacionados
Art. IX, XI
