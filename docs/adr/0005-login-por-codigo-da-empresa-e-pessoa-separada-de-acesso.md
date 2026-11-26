# ADR-0005: Login por código da empresa + usuário, com Pessoa separada de Acesso

## Status
Proposta

## Data
2026-11-26

## Contexto
Muitos colaboradores dos clientes não têm e-mail, e numa empresa familiar várias pessoas usam o mesmo e-mail. Mais tarde, uma pessoa poderá trabalhar em mais de uma empresa ([visão §2 e §7.1](../produto/visao-e-arquitetura.md)).

## Decisão
- O login é **código da empresa + usuário + senha**. O e-mail não identifica ninguém no login. **[Lucas]**
- **Pessoa** é a identidade única (nome, e-mail opcional, hash da senha, 2FA, bloqueio): é o usuário do ASP.NET Identity. **Acesso** é a ligação da pessoa com uma empresa: usuário, situação (`Pendente | Ativo | Desativado`), um cargo, as unidades e os produtos liberados. No MVP, uma pessoa tem um acesso. **[Proposta]**
- A arquitetura já prevê uma pessoa em várias empresas: basta um segundo acesso para a mesma pessoa, sem migrar dados. **[Lucas: arquitetura preparada]**
- O e-mail **não é único** (`RequireUniqueEmail = false`). Convite, redefinição de senha e 2FA sempre partem do acesso, nunca de uma busca por e-mail. **[Proposta]**
- O `sub` do token é o `AcessoId`, e `pessoa_id` vai numa claim própria. **[Proposta]**
- O código da empresa tem de 3 a 20 letras e dígitos, é guardado em maiúsculas, digitado sem diferenciar maiúsculas, e é único e **imutável**. O usuário tem de 3 a 30 caracteres (minúsculas, dígitos, `.`, `-`, `_`), é único na empresa e pode ser alterado pelo administrador, com auditoria e revogação das sessões. **[Proposta]**
- A Tarsys é uma empresa no cadastro, com código `TARSYS`. O staff é um acesso dessa empresa. **[Proposta]**

## Alternativas consideradas
- **E-mail como login:** exclui quem não tem e-mail e quebra quando duas pessoas usam o mesmo e-mail.
- **Pessoa e acesso numa só entidade:** mais simples hoje, mas exige migração quando vier "uma pessoa em várias empresas".
- **Staff fora do cadastro de empresas:** cria um segundo caminho de login só para a Tarsys.

## Consequências
- (+) Atende colaborador sem e-mail e família com e-mail compartilhado; o futuro multiempresa não exige migração.
- (−) Login e recuperação precisam sempre do código da empresa, e a pessoa tem de memorizá-lo (por isso ele é imutável).
- (−) Não dá para usar os fluxos prontos do Identity que buscam por e-mail.

## Artigos da constituição relacionados
Art. II, XI
