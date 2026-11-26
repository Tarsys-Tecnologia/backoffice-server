# ADR-0004: Token de 10 minutos validado pelos produtos e evento `AcessoRevogado`

## Status
Aceita

## Data
2026-11-26

## Contexto
Os produtos precisam validar o token sozinhos, sem depender do Backoffice no ar a cada requisição. Mas, quando um acesso é desativado ou alterado, a pessoa precisa sair na hora ([visão §4.3, §7.4 e §7.5](../produto/visao-e-arquitetura.md)).

## Decisão
- O access token é um **JWT assinado e não criptografado** (a criptografia padrão do OpenIddict fica desligada), validado pelos produtos com as chaves públicas de `/.well-known/jwks`. **[Proposta]**
- Validade de **10 minutos**, como parâmetro `auth.tokenAcesso.minutos` (5–15). **[Lucas, 26/11]**
- Ao desativar ou alterar um acesso, o Backoffice revoga os refresh tokens e grava na outbox o evento `AcessoRevogado { tenantId, acessoId, revogadoEm, motivo }`. **[Lucas, 26/11]**
- O produto guarda `acessoId → revogadoEm` e recusa todo token daquele `sub` com `iat < revogadoEm` (401 `NAO_AUTORIZADO`). A comparação é em segundos inteiros: o Backoffice publica `revogadoEm` truncado para o segundo. **[Proposta]**
- Empresa desativada não gera um evento por acesso: a configuração passa a trazer `empresa.ativa = false`, e o produto recusa toda requisição daquele tenant. **[Proposta]**
- Se o webhook atrasar, o pior caso é o vencimento do token (10 minutos).

## Alternativas consideradas
- **Só token curto:** a pessoa desativada continua usando o produto até o token vencer.
- **Introspecção a cada requisição:** revogação exata, mas acopla todos os produtos ao Backoffice no ar.

## Consequências
- (+) Na prática, revogação imediata, e os produtos continuam funcionando se o Backoffice cair.
- (−) Cada produto mantém uma pequena lista de revogações, que pode ser limpa depois de `revogadoEm + validade máxima do token`.
- (−) O formato das claims e o evento viram contratos (Art. VII), em `docs/contratos/`.

## Artigos da constituição relacionados
Art. VII, XI
