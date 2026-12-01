# Research: Cadastro mínimo do staff (002)

Decisões técnicas. Marcação: **[Lucas]**, **[Proposta]**, **[Builder]**. Base: a fundação (001) e os padrões do CRM por link (ADR-0012).

## R1. Agregados

- **Decisão:** `Empresa` é a raiz do agregado e contém as `Unidade`s (só se mexe em unidade pela empresa: a regra "ao menos uma unidade ativa" fica num lugar só). `Licenca` é outro agregado, que guarda o `EmpresaId`. `ProdutoTarsys` é catálogo (seed). **[Proposta]**
- **Alternativas:** unidade como agregado próprio (a regra da última unidade ativa precisaria de consulta fora do agregado).

## R2. Código da empresa único, inclusive com requisições simultâneas

- **Decisão:** o domínio normaliza para maiúsculas; índice único em `Codigo` (já em maiúsculas). A checagem antes de gravar dá a mensagem amigável no caso comum; a corrida é resolvida pelo índice: a `UnidadeDeTrabalho` captura a violação de unicidade do Postgres (`23505`), traduz o nome do índice para um código do catálogo (`IX_Empresa_Codigo` → `CODIGO_EMPRESA_DUPLICADO`, `IX_Licenca_Vigente` → `CONFLITO`) e o pipeline devolve `Result` de falha em vez de 500. **[Proposta]**
- Mudança na fundação: `IUnidadeDeTrabalho.ConfirmarAsync` passa a devolver `Error?` (nulo = confirmado), e o decorator `Transacao` devolve a falha. Coberto por teste das duas requisições simultâneas (SC-002).
- **Alternativas:** só checar antes (não resolve a corrida); lock de tabela (exagero).

## R3. Uma licença vigente por produto

- **Decisão:** índice único parcial `(EmpresaId, Produto) WHERE "Status" <> 'Cancelada'` (`IX_Licenca_Vigente`). Transições na entidade (FR-010), com `CONFLITO` para transição inválida. **[Proposta]**
- Transições e endpoints: `Trial → Ativa` por **ativar** (endpoint novo, a visão §8.3 só tinha suspender/reativar/cancelar); `Suspensa → Ativa` por **reativar**; `Trial|Ativa → Suspensa` por **suspender**; qualquer não cancelada → **cancelar**. Edição de plano e `validaAte` por `PUT` (prorrogar o trial). **[Proposta]**

## R4. Concorrência otimista

- **Decisão:** coluna de sistema `xmin` do Postgres como token de concorrência (Npgsql), exposta na API como `versao` (string) e devolvida no `PUT`. Versão desatualizada → 409 `CONFLITO`. **[Proposta]**
- **Alternativas:** coluna `Versao` própria (mais uma coluna sem ganho); `If-Match`/ETag (o front teria que tratar header; fica para depois).

## R5. Fuso horário

- **Decisão:** validar com `TimeZoneInfo.TryFindSystemTimeZoneById` aceitando só ids IANA (com `/`, ex.: `America/Araguaina`); padrão `America/Araguaina`. Funciona em Linux e no Windows (.NET com ICU). **[Proposta]**

## R6. Documento (CPF/CNPJ) — CNPJ alfanumérico

- **Decisão:** documento opcional; quando informado, aceita **CPF** (11 dígitos) ou **CNPJ** (14 posições), guardado sem pontuação, com validação dos dígitos verificadores. O CNPJ aceita o **formato alfanumérico** (12 posições com letras maiúsculas e dígitos + 2 dígitos verificadores), em vigor desde julho de 2026 (IN RFB 2.229/2024), além do numérico. **[Proposta]**
- **Correção na spec:** o edge case "só dígitos" foi trocado por "CPF numérico ou CNPJ numérico/alfanumérico".
- **Alternativas:** só numérico (recusaria empresas novas com CNPJ alfanumérico).

## R7. Acesso provisório do staff (até a 003)

- **Decisão:** **[Lucas: ambientes; Proposta: mecanismo]**
  - Esquema de autenticação `ChaveStaff` sempre registrado; o handler só aceita a chave quando o ambiente é `Development`, `Testes` ou `Staging`. Em qualquer outro, devolve "sem resultado" e toda chamada à API do staff recebe 401 (o 401 é o `NAO_AUTORIZADO` em ProblemDetails).
  - Header `X-Chave-Staff`; valor em `Staff:ChaveProvisoria` (secret de ambiente / User Secrets), comparado com `CryptographicOperations.FixedTimeEquals`; chave vazia ou com menos de 32 caracteres = esquema desligado.
  - Identidade gerada: cargo `StaffTarsys`, nome `staff (chave provisória)`. A política `Staff` exige o cargo. A 003 troca o esquema pelo token e mantém a política.
  - `IUsuarioAtual` passa a ser implementado na API, lendo as claims do usuário autenticado (`sub`, `name`, `tenant_id`), com `sistema` como fallback (jobs). A auditoria registra "staff (chave provisória)".
- **Alternativas:** não registrar o esquema fora de Development (o `[Authorize]` sem esquema lança exceção em vez de 401).

## R8. `[AdministrativeAccess]`

- **Decisão:** atributo da API que combina `[Authorize(Policy = "Staff")]` com a marca de "sem filtro por empresa" (Art. II). Teste de arquitetura: todo controller em `Controllers/Gestao/Staff*` tem o atributo. **[Proposta]**

## R9. Homologação no Render (US6, ADR-0013)

- **Decisão:** **[Lucas: Render gratuito; Proposta: o resto]**
  - `Dockerfile` multi-estágio: `mcr.microsoft.com/dotnet/sdk:10.0` para publicar, `mcr.microsoft.com/dotnet/aspnet:10.0` para rodar, usuário não root `app` (padrão da imagem), porta por `ASPNETCORE_HTTP_PORTS` (no Render, `10000`). `.dockerignore` sem `bin/`, `obj/`, `.env`, `.keys/`.
  - Render: web service "docker" a partir do repositório e da branch combinada, `ASPNETCORE_ENVIRONMENT=Staging`, health check em `/health/ready`; Postgres gratuito no mesmo workspace; variáveis: `ConnectionStrings__Backoffice`, `Staff__ChaveProvisoria`, `Cors__Origens__0`, `Banco__AplicarMigracoesAoIniciar=true`. O TLS termina no Render.
  - E-mail **desligado** em Staging (sem `Email:Smtp:Host`): a fila fica pendente e o envio imediato devolve `ENVIO_EMAIL_FALHOU`. As chaves do Data Protection ficam no disco efêmero do container (perdidas a cada deploy) — aceitável sem e-mail.
  - O Render precisa de acesso ao repositório no GitHub: o Lucas conecta o GitHub ao workspace ao criá-lo.
- **Alternativas:** Render pago (registrado na ADR-0013 como próximo passo); VPS (destino final).

## R10. CORS

- **Decisão:** política com as origens de `Cors:Origens` (lista). Vazia = sem CORS (padrão de Development e Production até haver front publicado). **[Proposta]**

## R11. Seed

- **Decisão:** `HasData` com ids fixos: `ProdutoTarsys` (`BACKOFFICE`, `CRM`, `TARSYSBOT`) e a empresa `TARSYS` com a unidade "Matriz", sem licença. **[Proposta]**

## R12. Listagem

- **Decisão:** paginação por página (`pagina` ≥ 1, `tamanhoPagina` 1–100, padrão 20), `busca` em código ou nome (sem diferenciar maiúsculas/acentos via `ILIKE` + `unaccent`? → só `ILIKE` na 002, sem extensão nova **[Proposta]**), filtro `status`; ordenação por nome. Projeção direta para DTO com `AsNoTracking`.

## R13. Pacotes

Nenhum pacote novo. CORS, autenticação e autorização já estão no ASP.NET Core; `xmin` e `23505` são do Npgsql já aprovado.
