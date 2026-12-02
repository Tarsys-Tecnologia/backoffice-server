# Revisão da feature 002 — Cadastro mínimo do staff

Registro das verificações de qualidade da fase final (T054–T058). Provas de "teste falha pelo motivo certo" de cada história estão sob as tasks no [tasks.md](tasks.md).

## T054 — API contra o contrato e contra os fluxos do front (Art. VII)

- **Rotas e métodos:** teste automático `ContratoStaffTests` compara as operações do [contrato](contracts/staff-api.openapi.yaml) com o OpenAPI gerado pela API, nos dois sentidos (nenhuma a mais, nenhuma a menos): 12 operações. Prova: renomeando a rota `reativar` da unidade, o teste falha.
- **Campos:** conferidos à mão os schemas `EmpresaResumo`, `PaginaEmpresas`, `EmpresaDetalhe`, `Unidade`, `Licenca`, `Produto`, `IdCriado`, `CriarEmpresa`, `EditarEmpresa`, `NomeUnidade`, `RegistrarLicenca`, `EditarLicenca` contra os DTOs e os testes de cada história. Iguais.
- **Diferença aceita:** em `EditarEmpresa` o contrato marca `fusoHorario` como obrigatório; a API aceita vazio e usa `America/Araguaina` (igual à criação). A doc do front diz isso.
- **Corrigido nesta revisão:**
  1. `docs/front/10`: unidades com o mesmo nome **no cadastro** dão 400 `VALIDACAO` (`errors.unidades`), não 409 como estava escrito.
  2. Nomes de campo em `errors` saíam em camelCase só na primeira parte (`contato.Email`). Agora cada parte (`contato.email`, `unidades[0]`), com teste. A doc 10 lista os nomes reais.

## T055 — Padrões

[`docs/padroes/README.md`](../../docs/padroes/README.md) atualizado: pasta `Seguranca/` da API, unicidade pelo banco com `TraducaoUnicidade`, concorrência otimista com `xmin`/`versao`, trava da raiz com `FOR UPDATE`, porta de leitura com projeção e escape do `ILIKE`, nomes de campo em `errors`. Índice de `docs/front/README.md` com os fluxos 10, 11 e 12.

## T056 — SQL das migrações (Art. VIII)

Script idempotente gerado com `dotnet ef migrations script AdicionarParametros AdicionarLicencas --idempotent --context GestaoDbContext`: [`sql/gestao.sql`](sql/gestao.sql). Só o contexto `Gestao` mudou na 002.

Revisado: só `CREATE TABLE` (`Empresa`, `ProdutoTarsys`, `Unidade`, `Licenca`), `CREATE INDEX` (únicos `IX_Empresa_Codigo`, `IX_Unidade_EmpresaId_NomeNormalizado`, o parcial `IX_Licenca_Vigente ... WHERE "Status" <> 'Cancelada'`, e `IX_Licenca_Produto`) e `INSERT` do seed (3 produtos, empresa `TARSYS` e unidade "Matriz", ids fixos). FKs só dentro de `gestao`, todas `ON DELETE RESTRICT`. Nenhum `DROP`, `RENAME` ou `ALTER` destrutivo. A coluna `xmin` que aparece no código C# da migração não é criada (é coluna de sistema do Postgres).

## T057 — Revisão de segurança (Art. XI) e FR-006

| Item | Situação |
|---|---|
| Chave provisória do staff | OK, com testes: só Development/Testes/Staging (Production → 401 mesmo com a chave certa), mínimo 32 caracteres, comparação em tempo constante, nunca em `appsettings`. Em Staging fica só na variável de ambiente do Render. Sai na 003 |
| Chave e dados de contato fora do log | OK, com teste novo (`LogsSemDadosDeContatoTests`): criação em corrida (caminho da exceção de banco) e pedido inválido; nem nome, e-mail, telefone, documento nem a chave aparecem no log. Prova: com `EnableSensitiveDataLogging` ligado, o teste falha |
| CORS | OK, com teste: só as origens de `Cors:Origens`; métodos e headers explícitos; sem `AllowCredentials` (a autenticação é por header, não por cookie). Vazio = nenhuma origem |
| Auditoria | OK: empresa, unidade e licença auditadas com o autor "staff (chave provisória)". Documento e contato são dados comerciais, auditados normalmente |
| Concorrência | OK, com testes: código e licença vigente por índice único; versão velha → 409; "ao menos uma unidade ativa" com a empresa travada (`FOR UPDATE`) — sem a trava, a corrida deixava a empresa sem unidade ativa |
| Busca | OK, com teste: `%` e `_` da busca são texto, não curinga |
| Imagem Docker | OK: usuário não root `app`; `.dockerignore` deixa fora `.env`, `.keys/`, `appsettings.*.local.json`, testes e docs |
| **FR-006 / Art. I — `Segmento`** | OK: `Segmento` só é validado no tamanho (100), gravado e devolvido nas leituras. Nenhuma regra, filtro, ordenação ou decisão usa o campo (conferido por busca em `src/`, fora das migrações) |

Pendências levadas para frente (não bloqueiam a 002):

1. **Data Protection em homologação:** chaves no disco efêmero do container (perdidas a cada deploy). Aceito em Staging sem e-mail (R9); em produção, volume persistido e chave cifrada (pendência 2 da 001).
2. **`IX_Licenca_Produto`:** índice criado pelo EF para a FK do produto; desnecessário com 3 produtos, mantido por ser barato.

## T058 — Cenário do "Pronto quando" (rodado em 2026-12-01)

Rodado contra a **imagem Docker** (`Dockerfile` da raiz) em `ASPNETCORE_ENVIRONMENT=Staging`, com Postgres 18 do compose num banco descartável, chave do staff temporária (apagada depois):

| # | Passo | Resultado |
|---|---|---|
| 1 | `GET /produtos` | 200, `BACKOFFICE,CRM,TARSYSBOT` |
| 2 | `POST /empresas` (`piloto`, 2 unidades) | 201 com `id` |
| 3 | Mesmo código em maiúsculas | 409 `CODIGO_EMPRESA_DUPLICADO` |
| 4 | Licença `Trial` no CRM e no Bot (datas `-03:00`) | 201 e 201 |
| 5 | `GET /empresas/{id}` | 200, 2 unidades, 2 licenças `Trial`, `validaDe` em UTC |
| 6 | Suspender, reativar, ativar numa `Ativa` | 204, 204, 409 `CONFLITO` |
| 7 | Sem a chave / chave errada | 401 `NAO_AUTORIZADO` / 401 |
| 8 | `comum."Auditoria"` | `Gestao.Empresa` 1, `Gestao.Unidade` 2, `Gestao.Licenca` 4 (2 registros + suspender + reativar). Nenhum 500 no log |

**Bug achado e corrigido por este cenário:** registrar licença com data no fuso do Brasil (`2026-12-01T00:00:00-03:00`, como um front manda) dava **500**: o Npgsql só grava `DateTimeOffset` em UTC em `timestamptz`. Os testes usavam datas em UTC e não pegavam. Correção: `Licenca` guarda `ValidaDe`/`ValidaAte` em UTC (mesmo instante). Testes novos (unitário e integração com `-03:00`) falharam antes da correção (`Expected Created, but found InternalServerError`) e passam depois.
