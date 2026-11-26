# ADR-0001: Monólito modular com os módulos Identidade e Gestao e banco próprio

## Status
Aceita

## Data
2026-11-26

## Contexto
O Backoffice responde por duas coisas para todos os produtos: quem é quem (login único) e o que cada empresa contratou. São assuntos com ritmos e riscos diferentes. O login pode um dia virar um serviço separado, e a gestão não pode depender dos detalhes dele ([visão §1, §3 e §10](../produto/visao-e-arquitetura.md)).

## Decisão
- Uma única API (.NET), organizada como monólito modular com dois módulos de negócio **[Lucas]**:
  - **Identidade** (schema `identidade`): pessoas, acessos, credenciais, 2FA, sessões, tokens, clientes OIDC, modo suporte e registro de autenticação;
  - **Gestao** (schema `gestao`): empresas, unidades, produtos, módulos, planos, licenças, parâmetros e destinos de webhook.
- O que é transversal fica no schema `comum`: auditoria e outbox.
- O banco é próprio (`tarsys_backoffice`). Nenhum produto lê esse banco, e o Backoffice não lê o banco dos produtos. **[Lucas]**
- Um módulo não lê tabelas do outro e não cria chave estrangeira entre schemas. A Identidade consulta empresa, unidade e licença pela interface interna `IGestaoConsulta`. **[Proposta]**

## Alternativas consideradas
- **Dois serviços separados (login e gestão):** dobra deploy, banco e monitoramento num momento em que a equipe é de dois sócios.
- **Módulo dentro do CRM:** o TarsysBot passaria a depender do CRM para logar (já descartado na ADR-0003 do CRM).
- **Um só módulo sem fronteira:** mais rápido no começo, mas impede separar o login depois sem reescrever.

## Consequências
- (+) Um deploy e um banco; o login pode ser extraído depois sem reescrever a gestão.
- (−) Exige disciplina de fronteira, verificada por testes de arquitetura (referências entre projetos e entre `DbContext`s).

## Artigos da constituição relacionados
Art. III
