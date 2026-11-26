# ADR-0008: A empresa nasce no Backoffice, e o id dela é o `TenantId` dos produtos

## Status
Proposta

## Data
2026-11-26

## Contexto
No código antigo, a empresa nascia no produto e o Backoffice só correlacionava. Com login único, o token precisa da empresa (`tenant_id`) antes de existir qualquer produto contratado ([visão §4.5, §8.1 e §9.2](../produto/visao-e-arquitetura.md)).

## Decisão
- A empresa e as unidades nascem no Backoffice. `Empresa.Id` é o `TenantId` de todos os produtos, e `Unidade.Id` é o mesmo id usado pelos produtos. **[Proposta, do pacote de entrada]**
- Quando um produto é liberado para a empresa, o Backoffice emite `TenantProvisionado` **v2**: o produto cria o tenant local com o id da empresa, o código, o fuso horário, as unidades e as listas padrão. **[Proposta]**
- A v2 **não cria usuário**: o administrador nasce no Backoffice, e os produtos criam o registro local do usuário a partir do token. A v1 (com bloco `admin`), que nenhum produto implementou, é marcada como descontinuada. **[Proposta]**
- No código e nos contratos, o nome é **Unidade**, como no CRM; "loja" é só como se fala. **[Proposta]**

## Alternativas consideradas
- **Empresa nasce no produto e o Backoffice correlaciona (código antigo):** o produto fica independente, mas o login único não tem a quem associar o acesso antes do primeiro produto.

## Consequências
- (+) Uma só fonte da verdade para empresa e unidade, e o `tenant_id` do token já é o `TenantId` dos produtos.
- (−) Os produtos dependem do provisionamento por evento para criar o tenant.
- (−) Muda o CRM: "o Backoffice não conhece os ids das unidades" deixa de valer (visão §12).

## Artigos da constituição relacionados
Art. II, VII
