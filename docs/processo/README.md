# Processo

O Backoffice segue os processos do Tarsys CRM **por link, sem cópia** ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md)). [Lucas, 26/11]

| Processo | Onde está |
|---|---|
| Quality gates G1–G7 | [`crm-server/docs/processo/quality-gates.md`](<../../../../Tarsys CRM/crm-server/docs/processo/quality-gates.md>) |
| Orquestração dos agentes | [`crm-server/docs/processo/orquestracao-agentes.md`](<../../../../Tarsys CRM/crm-server/docs/processo/orquestracao-agentes.md>) |
| Spec Kit | [spec-kit.md](spec-kit.md) (instalação deste repositório); comandos e ordem no [`crm-server/docs/processo/spec-kit.md`](<../../../../Tarsys CRM/crm-server/docs/processo/spec-kit.md>) |

## O que o Backoffice faz diferente

- **Checklist de segurança** em todo PR que toca o módulo Identidade, revisado por humano (Art. XI). Os itens são os do Art. XI e do checklist do [template de PR](../../.github/pull_request_template.md). Lista detalhada: **[Spec 003]**.
- **Fluxos para o front** atualizados no mesmo PR (Art. VII): o `/speckit-specify` preenche a seção *Fluxos para o front*, o `/speckit-tasks` gera a task de atualizar `docs/front/`, e o template de PR tem o item.
- **Spec Kit:** instalado com as pastas do `uv` fora do `AppData` (ver [spec-kit.md](spec-kit.md#windows-uv-dentro-do-app-claude)).
