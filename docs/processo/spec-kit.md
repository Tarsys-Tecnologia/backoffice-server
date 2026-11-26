# Spec Kit no projeto

Decisão: Spec Kit como fluxo oficial por feature, como no CRM ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md) → ADR-0010 do CRM). Os comandos, a ordem e os gates são os do [`crm-server/docs/processo/spec-kit.md`](<../../../../Tarsys CRM/crm-server/docs/processo/spec-kit.md>).

## Instalação

- **Versão instalada:** `specify-cli 1.4.5.dev0`, commit `a55782f` de `github/spec-kit` (o mesmo do CRM), integração `claude`, scripts `sh`, numeração de features sequencial. Instalado em 2026-11-26.
- **Comando:**

  ```powershell
  uvx --python 3.12 --from "git+https://github.com/github/spec-kit.git@a55782f" specify init --here --force --integration claude --script sh --non-interactive
  ```

- **Constituição:** o init preserva `.specify/memory/constitution.md` quando ele já existe (foi o que aconteceu). Mesmo assim, faça backup dela antes de rodar o init de novo.
- **Skills geradas:** `.claude/skills/speckit-*` (analyze, checklist, clarify, constitution, converge, implement, plan, specify, tasks). Elas fazem parte do repositório e devem ser versionadas.
- **Atualizar:** rodar o mesmo comando com o commit novo, numa branch própria, e revisar o diff. Preserve a constituição e os templates customizados (abaixo).

### Windows: uv dentro do app Claude

O app Claude é empacotado (MSIX), e o Windows redireciona o que ele grava em `AppData\Roaming`. Com isso, o `uv` não consegue instalar o Python ("Missing expected target directory for Python minor version link"). A saída é apontar as pastas do uv para fora do `AppData` antes de rodar o comando:

```powershell
$env:UV_PYTHON_INSTALL_DIR = "$HOME\.local\share\uv\python"
$env:UV_CACHE_DIR = "$HOME\.local\share\uv\cache"
$env:UV_TOOL_DIR = "$HOME\.local\share\uv\tools"
```

Num terminal comum, fora do app, isso não é necessário. Os scripts de `.specify/scripts/bash/` precisam do Git Bash (Git for Windows).

## Templates customizados

Copiados do CRM e adaptados ao Backoffice:

| Template | O que muda em relação ao original do Spec Kit |
|---|---|
| `plan-template.md` | Stack fixa (.NET, Identity, OpenIddict, `tarsys_backoffice`), Constitution Check com os 12 artigos do Backoffice, estrutura de pastas por módulo |
| `spec-template.md` | Seção obrigatória "Backoffice Tarsys — Impacto na plataforma" (módulos, quem usa, parâmetros, contratos, segurança e LGPD) |
| `tasks-template.md` | Testes obrigatórios e escritos antes (Art. VI); teste de isolamento entre empresas por endpoint; teste de contrato por evento; caminhos `Tarsys.Backoffice.*` por módulo; revisão com checklist de segurança no módulo Identidade |

`checklist-template.md` e `constitution-template.md` ficaram iguais aos do Spec Kit.
