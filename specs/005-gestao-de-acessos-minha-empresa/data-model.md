# Data Model: Gestão de acessos ("Minha empresa")

**Nenhuma mudança de esquema e nenhuma migração.** A feature usa o que a 003 e a 004 já gravam; o que é novo é comportamento e leitura.

## Entidades usadas (já existem)

| Entidade | Schema | Uso na 005 |
|---|---|---|
| `Acesso` | `identidade` | Alvo das operações; `Cargo`, `Situacao`, `Unidades` (`AcessoUnidade`), `Produtos`, versão (concorrência otimista, já usada pelo staff) |
| `Pessoa` | `identidade` | Nome e e-mail do acesso (só leitura pelo cliente, R5) |
| `Empresa`, `Unidade`, `Licenca` | `gestao` | Lidas pela `IGestaoConsulta` da 003 (sem FK entre schemas) |
| `Auditoria` | `comum` | Registro de cada operação, com quem fez (R8) |
| `OutboxMensagem` | `comum` | `AcessoRevogado` (004) e e-mails de convite, como hoje |

## Tipos novos (Application, não persistidos)

### `AtorAcessos` (R1)

| Variante | Dados | Vem de |
|---|---|---|
| `Staff` | — | Rotas do staff (`[AdministrativeAccess]`) |
| `Administrador` | `AcessoId` | Token do `conta-web` + acesso lido do banco |
| `Gerente` | `AcessoId`, `Unidades` (ativas) | Token do `conta-web` + acesso lido do banco |

Regras de montagem: acesso existe, é da empresa do `tenant_id`, está `Ativo` e tem cargo `Administrador` ou `Gerente`; senão 403 `PROIBIDO`.

### `PoliticaAcessos` (R1, R4, R6): regras por ator

| Regra | Staff | Administrador | Gerente |
|---|---|---|---|
| Ver um acesso | todos da empresa da rota | todos da empresa | `Colaborador` com ao menos uma unidade dele |
| Criar | qualquer cargo (regras da 003) | `Administrador`, `Gerente`, `Colaborador` | só `Colaborador`, unidades ⊆ as dele |
| Mudar cargo | sim | sim (último Administrador protegido) | não (403) |
| Unidades no `PUT` | substitui | substitui | mescla: `(antes − dele) ∪ pedidas`, pedidas ⊆ dele |
| Produtos | licenciados | licenciados | licenciados (Q3) |
| Próprio acesso | — | 403 em toda ação (Q4) | 403 em toda ação (Q4) |

### Leituras novas

| Leitura | Campos | Observação |
|---|---|---|
| `PaginaAcessos` | `itens[]` (`id`, `nome`, `usuario`, `email`, `cargo`, `unidades`, `produtos`, `situacao`, `versao`), `total` | Filtros: situação, unidade, busca; alcance do ator (R3) |
| `EmpresaDoAtor` | `codigo`, `nome`, `unidades[]` (`id`, `nome`, `ativa`), `produtos[]` (`produto`, `vagasUsadas`, `vagasTotal = null`) | Gerente: só as unidades dele (R7) |

## Transições

As de `Acesso` não mudam (`Pendente → Ativo` na ativação; `Ativo ↔ Desativado`; senha provisória). O que muda é **quem** pode disparar cada uma (tabela acima). Toda transição que já revogava sessões e mandava `AcessoRevogado` continua igual.
