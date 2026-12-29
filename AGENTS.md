# Database development

- During initial development, rebuild the initial EF migration from the current entity model and recreate the owned development schemas instead of adding upgrade migrations.
- Create an incremental migration only when the owner explicitly requests one.
- Preserve unrelated databases and schemas. Recreate only the selected disposable development database or the owned content schemas.
- Keep the PowerShell and Bash database workflows equivalent.

# Project board

- The OrdyCMS board is http://192.168.1.137:9443/secure/RapidBoard.jspa?rapidView=4 (project OR).
- Create a Jira task in project OR before starting each requested implementation action, and record its validation results.

# Append-only data model

- All application model tables are append-only: INSERT is the only allowed data mutation. UPDATE and DELETE are prohibited.
- Represent edits as new immutable versions. Reuse unchanged schema and content nodes; create only the changed node and its ancestor path.
- Select active schema and content versions by appending activation records. Preserve all previous selections and versions.
- Allocate version and activation numbers without updating stored counters. Build and validate each new version within one transaction.
- Enforce these rules in PostgreSQL as well as application code. Development schema recreation and explicitly requested migration DDL are separate from application data mutations.

## Interface wording

- Avoid em and en dashes in UI text. Use a short hyphen or rephrase the sentence.
- Use one publication action for the selected version. Show «Опубликовать» for a draft and «Снять с публикации» for the published version.
