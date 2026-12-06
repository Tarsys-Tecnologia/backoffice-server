# Revisão da feature 005 — Gestão de acessos ("Minha empresa")

Registro das verificações da fase final (T022–T027). As evidências de cada task estão sob ela no [tasks.md](tasks.md).

## Ordem do trabalho (Art. VI)

Os testes da fundação foram escritos primeiro e falharam pelo motivo certo (T003, T004, T006: tipos inexistentes). Como os seis casos de uso do staff passaram a receber o ator na fundação (T009), as regras por cargo e os controllers entraram junto; os testes das histórias (T011–T023) foram escritos depois do código da fundação e funcionaram como verificação. Os vermelhos que apareceram estão registrados: Gerente sem e-mail (T011), ordem de erros do próprio acesso (T015), status da ativação (T023), ordem das unidades com o mesmo horário de criação e o filtro do contrato da 003 (T026).

## T022 — Contrato (Art. VII, FR-019)

`ContratoMinhaEmpresaTests`: as 9 operações de [`minha-empresa-api`](contracts/minha-empresa-api.openapi.yaml) são exatamente as do OpenAPI gerado para `/api/v1/empresa` e `/api/v1/acessos*`. O teste do contrato do staff da 003 (`ContratoLoginUnicoTests`) filtrava qualquer caminho com `/acessos` e passou a pegar as rotas novas; o filtro agora exige `/api/v1/empresas/` no começo (só o teste mudou).

Nada muda em `docs/contratos/`: token, claims e eventos são os da 003 e da 004.

## T023 — "Pronto quando" (FR-021, SC-001)

`ProntoQuandoMinhaEmpresaTests`: Administrador cria o Gerente → convite chega → Gerente ativa e entra pelo `conta-web` com o código do e-mail → cria Colaborador sem e-mail → senha provisória → o colaborador entra, troca a senha e pega token do CRM → Gerente desativa → refresh recusado e `entrar` recusado → Gerente tenta criar outro Gerente → 403 `CARGO_NAO_PERMITIDO`.

## T024–T025 — Documentação

- **Front (SC-005):** [`09`](../../docs/front/09-minha-empresa-gestao-de-acessos.md) fechado: tabela por cargo com as decisões Q2–Q4, os 9 endpoints com campos, paginação, ordem dos erros e todos os códigos que a API devolve. Conferido contra os DTOs e os testes. `04` e `05` apontam o caminho pela "Minha empresa"; `00`, `10`, `13` e `14` trocam "até a 005" por "até o painel do staff ter login" (Q1); índice atualizado.
- **[`docs/padroes/README.md`](../../docs/padroes/README.md):** seção da 005 (um caso de uso com vários atores, ordem dos erros, política `MinhaEmpresa`, filtro de alcance no SQL).
- **[`docs/processo/homologacao-render.md`](../../docs/processo/homologacao-render.md):** escopo do `conta-web` e como a área é provada sem front. Só orientação: nada mexido no Render.

## T026 — Quickstart

Resultado em [tasks.md](tasks.md#phase-8-contrato-ponta-a-ponta-e-documentação) (T026). O roteiro manual na homologação espera o front da "Minha empresa" (o token do `conta-web` só sai pelo navegador).

## T027 — Revisão

### Padrões

- Controllers finos: tiram a empresa e quem pede do token (`MinhaEmpresa.QuemPede`) e despacham um command ou query; nenhuma regra no controller.
- CQRS sem caso de uso novo para escrita: os seis handlers do staff recebem o `Solicitante`; a diferença por cargo fica na `PoliticaAcessos` (pura, 13 testes unitários) e no `ResolvedorAtor` (7 testes).
- Leitura por projeção `AsNoTracking`, filtros e alcance do Gerente no SQL, `total` com os mesmos filtros.
- Porta entre módulos: só um método novo (`UnidadesAsync`) na `IGestaoConsulta` que já existia; nenhuma porta nova (Art. III). Sem pacote, sem migração.

### Spec

Cada FR tem teste: FR-001 (autorização, 7), FR-002/FR-003/FR-020 (isolamento, 15, com retrato do alvo antes e depois), FR-004 e FR-011–FR-015 (Administrador, 4), FR-005–FR-009 e FR-012 (Gerente, 8), FR-010 (próprio acesso, 6), FR-016/FR-017 (empresa, 3), FR-019 (contrato), FR-021 (pronto quando). FR-018: nenhum código mudou na chave do staff; só o texto dos fluxos.

### Segurança

- Token só do `conta-web` com o escopo `backoffice.acessos`, `aud` BACKOFFICE e cargo Administrador/Gerente; token de produto ou de serviço → 403; chave do staff → 401; token do `conta-web` nas rotas do staff → 403.
- Cargo, situação e unidades de quem pede são relidos do banco em todo pedido: desativação, rebaixamento e unidade tirada valem no pedido seguinte (testado).
- Fora do alcance = 404 em todas as rotas, sem mudar nada no banco; a lista do Gerente não abre o alcance nem com filtro por unidade de outra pessoa.
- Senha provisória com `Cache-Control: no-store`; nenhum dado novo em log (o registro do caso de uso só leva nome e código).

### Achados

1. **[Corrigido]** Ordem de erros da research R6: com "alcance antes do próprio acesso", o Gerente receberia 404 sobre si mesmo e a Q4 pede 403. O próprio acesso passou a vir antes do alcance (não revela nada: é o acesso de quem pede). Research, contrato e fluxo 09 atualizados.
2. **[Corrigido]** Unidade desativada em outro lugar travaria o `PUT` do Gerente (ele não pode tirá-la e a regra da 003 recusa unidade inativa): as unidades que ele mantém sem poder mexer só ficam se estiverem ativas.
3. **[Corrigido]** `GET /empresa` devolvia as unidades criadas no mesmo instante em ordem instável; agora ordem de criação e nome.
4. **[Registrado, sem mudança]** O cliente não promove a Gerente ou Administrador quem não tem e-mail (regra da 003 + R5: e-mail só pelo staff). O fluxo 09 explica; se o piloto pedir, uma feature futura dá ao cliente a troca de e-mail com confirmação.
5. **[Menor, existente]** A lista paginada carrega unidades e produtos de cada item numa consulta só (aviso do EF de várias coleções). Com até 100 itens por página é aceitável; vira `AsSplitQuery` se a lista crescer.

Nenhum achado bloqueante.
