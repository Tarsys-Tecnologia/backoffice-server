# Sessão e token por produto — desenho (feature 011)

Roadmap: [011](../../produto/roadmap-features.md#011--sessão-e-token-por-produto-lucas-2112). Depende de 003, 007 e 010. Decisões marcadas **[Lucas]** vieram da conversa de 21 e 22/12/2026; as marcadas **[Minha escolha]** são propostas para revisão.

## Por quê

Hoje o ocioso e o máximo da sessão e a validade do token dependem só do **cargo** (visão §7.5): colaborador com máximo de 12 h e ocioso de 2 h, privilegiado com 12 h e 30 min. Serve a loja e o escritório, não a um produto de campo. O **Tarsys Agro** tem pessoas que ficam cerca de 1 dia sem sinal no retiro e precisam voltar ao app sem logar de novo. O que precisa sobreviver ao dia offline é o **refresh token** (o access token de minutos pode vencer sem problema); por isso o ocioso e o **máximo** do Agro precisam ser de dias.

## Objetivos

- Cada produto pode ter o seu perfil de tempos de sessão, e o refresh token vence pela regra do **produto do token** (`aud`) e do cargo do acesso.
- CRM e Bot seguem exatamente como hoje, sem configuração nova.
- Só o staff altera os perfis, pela API de produtos (010), sem mexer em código. A empresa não sobrescreve. **[Lucas]**
- Limites do Agro: ocioso de até **7 dias** e máximo de até **30 dias**. **[Lucas]**

## Fora do escopo

- Credencial de aparelho ou PIN offline: fica no produto (roadmap).
- Aplicar no servidor a regra "renovar só com ação da pessoa": o servidor não vê atividade. Ela continua um contrato dos fronts, e o `docs/contratos/token.md` passa a dizer que um app com fila offline renova ao sincronizar. **[Minha escolha]**
- O token de serviço (`EmitirTokenServico`) e a sessão do cookie em `login.tarsys.com.br` (`ObterSessao`): seguem pelos parâmetros do Sistema por cargo.
- Nível Plano e tela de parâmetros: não são usados.

## Abordagens consideradas

- **A. Escopo `Produto` nos parâmetros `auth.*`.** Mantém o modelo de parâmetros, mas a faixa mín–máx é da definição e não por escopo; faria falta uma tabela de faixas por produto de qualquer forma.
- **B. Perfil de sessão no próprio produto.** Escolhida **[Lucas]**: uma migration pequena, teto técnico igual para todos no código, sem herdar a faixa global.
- **C. Nível Plano.** Descartada: o plano é a oferta comercial da licença da empresa, não uma regra do produto.

## Desenho

**Dados.** `ProdutoTarsys` ganha um perfil opcional com cinco campos inteiros anuláveis: `TokenAcessoMinutos`, `ColaboradorOciosoMinutos`, `ColaboradorMaximoHoras`, `PrivilegiadaOciosoMinutos`, `PrivilegiadaMaximoHoras`. Cada campo vazio herda o valor de hoje (parâmetro do Sistema ou da empresa). Colunas anuláveis na tabela do produto, uma migration. **[Minha escolha]**

**Teto técnico (no domínio, igual para todos os produtos).**

| Campo | Mínimo | Máximo |
|---|---|---|
| `TokenAcessoMinutos` | 5 | 15 |
| `*OciosoMinutos` | 5 | 10080 (7 dias) |
| `*MaximoHoras` | 1 | 720 (30 dias) |

Os dois cargos usam o mesmo teto; o staff define os valores com cuidado. **[Minha escolha]** Além do teto, o ocioso efetivo não pode passar do máximo efetivo (conferido ao gravar, com os valores herdados incluídos).

**Precedência.** Campo do perfil do produto preenchido vence; senão vale a resolução atual (valor da empresa, depois padrão do Sistema). Clientes sem produto (`backoffice-web`, `conta-web`) não têm perfil e ficam como hoje. **[Minha escolha]**

**Emissão do token.** No `EmitirToken` o produto do cliente passa a ser resolvido **antes** da conferência de ocioso e máximo (hoje a conferência vem antes, só com o cargo). `ParametrosAuth.TemposAsync` recebe o perfil do produto (via `ICatalogoProdutos`, que passa a devolver o perfil) e o caminho do suporte usa o mesmo cálculo. O refresh token segue a regra atual: `min(ocioso, restante do máximo)`. A sessão de login (`SessaoLogin`) continua uma só por pessoa, e a última atividade é compartilhada entre produtos. **[Minha escolha]**

**API (staff).** `PUT /api/v1/produtos/{produto}/sessao` substitui o perfil inteiro (campo `null` volta a herdar); o `GET` de produtos passa a devolver o perfil. Só para produto licenciável (BACKOFFICE devolve 422). Erro de faixa ou ocioso maior que o máximo devolve 400, como na 010. Sem cache: a mudança vale a partir da próxima emissão ou renovação, e os refresh tokens já emitidos mantêm a validade com que saíram até serem renovados. **[Minha escolha]**

## Pronto quando

- Com o mesmo login, um colaborador tem sessão de 12 h no CRM e, com o perfil do Agro (ex.: ocioso 7 dias, máximo 30 dias), um refresh que vive de acordo, e um teste confirma que cada refresh token vence na validade do seu produto.
- CRM e Bot sem perfil têm os mesmos valores de hoje.
- Um valor acima do teto, ou ocioso maior que o máximo, é recusado.
- Um produto com perfil e o caminho de suporte usam a mesma regra.
- Docs atualizados: `token.md`, fluxo 07 do front, `produtos-api.openapi.yaml`, visão §7.5 (a pendência de 21/12 sai) e roadmap.

## Fica para o construtor

- Confirmar que o refresh token do OpenIddict aceita validade de dias por principal (`SetRefreshTokenLifetime`) sem um teto padrão do servidor que a reduza.
- Nomes dos arquivos, da migration e dos testes, seguindo o padrão da 010.
