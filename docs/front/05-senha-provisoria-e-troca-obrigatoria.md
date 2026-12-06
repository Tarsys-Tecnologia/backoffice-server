# 05 — Senha provisória e troca obrigatória

Fontes: [visão §7.3](../produto/visao-e-arquitetura.md). Comum: [00 — Referência](00-referencia-comum.md) (§3 CSRF, §5 erros).

## Quando acontece

- **Colaborador sem e-mail:** o Administrador ou o Gerente cria o acesso e gera uma **senha provisória**, mostrada **uma vez** na tela de quem gerou (área "Minha empresa", fluxo 09). Quem gerou passa a senha pessoalmente. **[Proposta, do pacote]**
- O mesmo serve para o colaborador sem e-mail que esqueceu a senha.
- No primeiro login com a senha provisória, o `entrar` (fluxo 02) ou o `codigo` (fluxo 03) responde `etapa: "TrocarSenha"`.

## Diagrama

```mermaid
sequenceDiagram
    actor G as Gerente (Minha empresa)
    actor C as Colaborador
    participant ME as Front "Minha empresa"
    participant FL as Front de login
    participant BO as Backoffice
    G->>ME: Gerar senha provisória
    ME->>BO: POST /api/v1/acessos/{id}/senha-provisoria (Bearer)
    BO-->>ME: 200 { senhaProvisoria, validaAte }
    ME-->>G: mostra uma vez, com Copiar
    G-->>C: entrega a senha pessoalmente
    C->>FL: código da empresa + usuário + senha provisória
    FL->>BO: POST /autenticacao/entrar
    BO-->>FL: 200 { etapa: "TrocarSenha" }
    C->>FL: nova senha + confirmação
    FL->>BO: POST /autenticacao/trocar-senha
    BO-->>FL: 200 { etapa: "Concluido" }
    FL->>BO: navega para retorno (/connect/authorize)
```

## Estados da tela

**Na "Minha empresa" (quem gera):**

| Estado | O que aparece |
|---|---|
| `confirmar` | "Gerar uma senha provisória para Carlos? A senha atual dele deixa de valer e ele sai de todos os produtos." **Gerar** / **Cancelar** |
| `mostrando-senha` | Quadro com a senha em fonte monoespaçada, botão **Copiar**, e o aviso "Esta senha aparece só agora e vale até 09/12 às 12h. Carlos vai trocá-la no primeiro acesso." Botão **Fechar** pede confirmação ("Você anotou a senha?") |
| `fechado` | A senha não pode ser vista de novo; só gerar outra |

**No front de login (quem recebe):**

| Estado | O que aparece |
|---|---|
| `trocar-senha` | "Crie uma senha nova para continuar." Campos **Nova senha** e **Confirmar senha**, regras visíveis. Sem link para pular. Link **Sair** (fluxo 08) |
| `enviando` | Botão desabilitado |
| `sessao-expirada` | "Sua sessão expirou. Entre de novo com a senha provisória." → fluxo 02 |

## Passo a passo

**Quem gera:** confirmar → `POST /senha-provisoria` → mostrar a senha → ao fechar, descartar a senha da memória da tela.

**Quem recebe:** fluxo 02 → `etapa: "TrocarSenha"` → `GET /sessao` (regras de senha e CSRF) → `POST /trocar-senha` → `Concluido` → navegar para o `retorno`.

## Endpoints

### `POST https://login.tarsys.com.br/api/v1/acessos/{id}/senha-provisoria` **[Definido na 005: Administrador ou Gerente pela "Minha empresa", fluxo 09; o staff usa `POST /api/v1/empresas/{empresaId}/acessos/{id}/senha-provisoria`, fluxo 13]**

Headers: `Authorization: Bearer <access token de conta-web>`. Corpo vazio.

| Campo da resposta 200 | Tipo | Descrição |
|---|---|---|
| `senhaProvisoria` | string | Mostrar como veio. Formato: 12 letras minúsculas e dígitos, sem `l`, `o`, `0` e `1` (para ditar sem confusão) **[Definido na 003]** |
| `validaAte` | string (date-time UTC) | Mostrar no fuso da empresa |

```json
{ "senhaProvisoria": "k7mq3vxa9ret", "validaAte": "2026-12-09T15:00:00Z" }
```

Resposta com `Cache-Control: no-store`. A tela não guarda a senha em lugar nenhum.

### `POST https://login.tarsys.com.br/api/v1/autenticacao/trocar-senha` **[Definido o endpoint]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`; `credentials: "include"` (sessão parcial).

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `senhaAtual` | string \| null | só na troca voluntária | Na etapa `TrocarSenha` não vai (a sessão já provou a provisória). Com a sessão completa (troca voluntária, pessoa logada), é obrigatória | `"minha senha antiga"` |
| `novaSenha` | string | sim | Regras de senha do fluxo 04, e diferente da senha provisória | `"lua-verde-praia"` |

Resposta 200: `{ "etapa": "Concluido" }`. As regras (tamanho mínimo da empresa) vêm em `GET /sessao` no campo `regrasSenha` `{ tamanhoMinimo, tamanhoMaximo }` **[Definido na 003]**. A troca derruba as **outras** sessões do acesso (a de quem trocou continua) e revoga os tokens já emitidos para ela.

## Erros e o que a tela faz

| `code` | HTTP | Onde | Quando | Tela |
|---|---|---|---|---|
| `CREDENCIAIS_INVALIDAS` | 401 | `entrar` | Senha provisória vencida ou errada | Mensagem genérica do fluxo 02 + ajuda: "Senha provisória vencida? Peça uma nova ao seu gerente." |
| `VALIDACAO` | 400 | `trocar-senha` | Senha fora das regras ou igual à provisória (`errors.novaSenha`); senha atual faltando ou errada na troca voluntária (`errors.senhaAtual`) | Mensagem no campo |
| `NAO_AUTORIZADO` | 401 | `trocar-senha` | Sessão parcial vencida | Estado `sessao-expirada` |
| `NAO_ENCONTRADO` | 404 | `senha-provisoria` | Acesso de outra empresa, ou fora das unidades do Gerente | "Acesso não encontrado." |
| `CARGO_NAO_PERMITIDO` | 403 | `senha-provisoria` | Gerente gerando para Gerente ou Administrador | "Você não pode fazer isso com este cargo." |

## Sessão e tempos

| Regra | Valor |
|---|---|
| Validade da senha provisória | `auth.senhaProvisoria.validadeHoras` = 72 h |
| Ao gerar | A senha anterior deixa de valer e as sessões da pessoa são encerradas (o evento `AcessoRevogado` para os produtos é da 004) **[Definido na 003]** |
| Ao trocar | As outras sessões do acesso são encerradas |

## Situação

**Definido e implementado na 003** (fase 5): etapa `TrocarSenha` sem token antes da troca, provisória vencida = `CREDENCIAIS_INVALIDAS`, `regrasSenha` em `GET /sessao`, troca voluntária com `senhaAtual`, outras sessões derrubadas. A geração da senha provisória pelo staff é a fase 6 (fluxo 13); pelo Administrador e Gerente, a 005.
