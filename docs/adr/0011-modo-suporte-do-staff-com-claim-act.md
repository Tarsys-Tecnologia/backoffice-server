# ADR-0011: Modo suporte do staff com sessão de suporte e claim `act`

## Status
Aceita (spec 006, G1 e G2 aprovados por Lucas em 06/12/2026; implementada na branch `006-modo-suporte-staff`)

## Data
2026-11-26

## Contexto
O staff da Tarsys precisa entrar no produto de um cliente para ajudar ou corrigir algo. Sem regra, isso vira senha compartilhada ou acesso sem rastro, e o cliente não sabe o que a Tarsys fez ([visão §7.6](../produto/visao-e-arquitetura.md)).

## Decisão
- O staff entra com o próprio acesso (empresa `TARSYS`, 2FA obrigatório) e abre uma **sessão de suporte**: `POST /api/v1/suporte/sessoes { empresaId, produto, motivo }`. Motivo obrigatório; duração `auth.suporte.duracaoMinutos`; pode ser encerrada antes. **[Proposta, do pacote]**
- O front do produto inicia o login com `suporte_sessao_id`. O token emitido leva o `tenant_id` do cliente, `cargo = Administrador`, `unidades = "*"` e a claim `act` (formato do RFC 8693) identificando o staff. **[Proposta, do pacote]**
- O `sub` do token de suporte é o `AcessoId` do próprio staff. O produto cria o registro local desse usuário marcado como suporte, e ele nunca conta para `MaxUsuarios`. **[Proposta]**
- O produto grava o `act` em cada ação auditada. O Backoffice guarda todas as sessões de suporte (quem, empresa, produto, motivo, início e fim). Uma tela para o cliente ver essas sessões fica para depois. **[Proposta]**

### Decisões da spec 006 [Lucas, 06/12]
- **Q1:** só `crm-web` e `bot-web` aceitam `suporte_sessao_id`; `backoffice-web` e `conta-web` recusam (`access_denied`).
- **Q2:** encerrar antes do prazo (manual ou pela revogação do acesso do staff) derruba a renovação daquela sessão e publica `AcessoRevogado` v1 com o motivo novo `SuporteEncerrado`, só para o produto da sessão. Vencer no prazo não gera evento (os tokens não passam do fim).
- **Q3:** uma sessão ativa por staff, empresa e produto (409 com o id da ativa).
- **Q4:** qualquer staff encerra, com registro de quem encerrou.
- **Q5:** o painel recebe `urlEntrada` (configuração `Suporte:UrlEntrada:<PRODUTO>` com `{id}`); o caminho é combinado com cada produto.
- **Q6:** licença suspensa ou vencida entra (o produto aplica somente leitura); cancelada ou empresa desativada recusa no authorize.
- Duração: `auth.suporte.duracaoMinutos` do Sistema (60 min), sem sobrescrita por empresa. Só o token do painel abre e encerra (a chave provisória consulta).

## Alternativas consideradas
- **Staff usa um acesso criado dentro do cliente:** é senha compartilhada, sem prazo e sem distinguir o staff de um usuário do cliente.
- **Staff com acesso permanente a todos os clientes:** sem motivo nem prazo, e fere o isolamento entre empresas (Art. II).

## Consequências
- (+) Toda ação do staff num cliente tem motivo, prazo e autor identificado, visível para o cliente.
- (−) Os produtos precisam entender a claim `act` e o usuário de suporte (contrato de claims, Art. VII).

## Artigos da constituição relacionados
Art. II, VII, XI
