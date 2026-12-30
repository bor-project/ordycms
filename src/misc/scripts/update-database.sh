#!/usr/bin/env bash
set -euo pipefail

ordy_root=$(cd -- "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd -P)
ordy_dotnet=${DOTNET_PATH:-dotnet}

if [[ -z "${ConnectionStrings__Content:-}" || "${ConnectionStrings__Content//[[:space:]]/}" == '' ]]; then
    printf '%s\n' 'Set ConnectionStrings__Content before running database migrations.' >&2
    exit 1
fi

cd "$ordy_root"
"$ordy_dotnet" tool restore
"$ordy_dotnet" ef database update \
    --project 'src/server/OrdyCMS.Data' \
    --startup-project 'src/server/OrdyCMS.Api' \
    --context ContentDbContext
"$ordy_dotnet" ef database update \
    --project 'src/server/OrdyCMS.Data' \
    --startup-project 'src/server/OrdyCMS.Api' \
    --context MediaDbContext
