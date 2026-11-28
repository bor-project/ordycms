#!/usr/bin/env bash
set -euo pipefail

ordy_script_dir=$(CDPATH= cd -- "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
ordy_root=$(cd -- "$ordy_script_dir/../../.." && pwd -P)
ordy_data="$ordy_root/src/server/OrdyCMS.Data"
ordy_dotnet=${DOTNET_PATH:-dotnet}
ordy_migration=${1-InitialContent}
ordy_rebaseline=true
if [[ $# -gt 0 ]]; then
    ordy_rebaseline=false
fi
ordy_staging=''
ordy_temp_root=''
ordy_rollback=false

external_snapshots() {
    find "$ordy_data" -type d \( -name bin -o -name obj \) -prune -o \
        -type f -name '*ModelSnapshot.cs' -print0 |
        while IFS= read -r -d '' ordy_snapshot; do
            if [[ ${ordy_snapshot%/*} != "$ordy_data/Migrations" ]]; then
                printf '%s\0' "$ordy_snapshot"
            fi
        done
}

complete_initial_migration() {
    ordy_initial_file=''
    ordy_initial_count=0
    for ordy_file in "$ordy_data"/Migrations/*_InitialContent.cs; do
        if [[ -f "$ordy_file" ]]; then
            ordy_initial_file=$ordy_file
            ordy_initial_count=$((ordy_initial_count + 1))
        fi
    done
    if [[ "$ordy_initial_count" -ne 1 ]]; then
        printf '%s\n' 'EF Core did not create exactly one InitialContent migration.' >&2
        return 1
    fi
    awk '
        {
            sub(/\r$/, "")
            lines[NR] = $0
            if ($0 ~ /^[[:space:]]*protected override void Up\(MigrationBuilder migrationBuilder\)$/) {
                up = NR
                match($0, /[^ \t]/)
                indent = substr($0, 1, RSTART - 1)
            }
            if ($0 ~ /^[[:space:]]*protected override void Down\(MigrationBuilder migrationBuilder\)$/) {
                down = NR
            }
        }
        END {
            for (i = down - 1; i > up; i--) {
                if (lines[i] == indent "}") { up_end = i; break }
            }
            for (i = NR; i > down; i--) {
                if (lines[i] == indent "}") { down_end = i; break }
            }
            if (!up || !down || !up_end || !down_end || lines[down + 1] != indent "{") {
                exit 1
            }
            for (i = 1; i <= NR; i++) {
                if (i == up_end) {
                    print indent "    global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Up(migrationBuilder);"
                }
                if (i == down_end) {
                    print indent "    migrationBuilder.DropSchema(name: \"content\");"
                }
                print lines[i]
                if (i == down + 1) {
                    print indent "    global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Down(migrationBuilder);"
                }
            }
        }
    ' "$ordy_initial_file" > "$ordy_staging/InitialContent.cs" || {
        printf '%s\n' 'The generated InitialContent migration has an unsupported layout.' >&2
        return 1
    }
    mv "$ordy_staging/InitialContent.cs" "$ordy_initial_file"
}

restore_sources() {
    ordy_restore_failed=false
    for ordy_directory in Context Entity Migrations; do
        ordy_target="$ordy_data/$ordy_directory"
        ordy_saved="$ordy_staging/Backup/$ordy_directory"
        if ! mkdir -p "$ordy_target"; then
            ordy_restore_failed=true
            continue
        fi
        for ordy_file in "$ordy_target"/*.cs; do
            if [[ -f "$ordy_file" ]]; then
                rm -f "$ordy_file" || ordy_restore_failed=true
            fi
        done
        for ordy_file in "$ordy_saved"/*.cs; do
            if [[ -f "$ordy_file" ]]; then
                cp -p "$ordy_file" "$ordy_target/${ordy_file##*/}" || ordy_restore_failed=true
            fi
        done
    done
    while IFS= read -r -d '' ordy_file; do
        ordy_relative=${ordy_file#"$ordy_data"/}
        if [[ ! -f "$ordy_staging/Backup/Snapshots/$ordy_relative" ]]; then
            rm -f "$ordy_file" || ordy_restore_failed=true
        fi
    done < <(external_snapshots)
    while IFS= read -r -d '' ordy_file; do
        ordy_relative=${ordy_file#"$ordy_staging/Backup/Snapshots"/}
        mkdir -p "$(dirname "$ordy_data/$ordy_relative")" || ordy_restore_failed=true
        cp -p "$ordy_file" "$ordy_data/$ordy_relative" || ordy_restore_failed=true
    done < <(find "$ordy_staging/Backup/Snapshots" -type f -name '*ModelSnapshot.cs' -print0)
    [[ "$ordy_restore_failed" == false ]]
}

cleanup() {
    ordy_exit_code=$?
    trap - EXIT
    if [[ "$ordy_rollback" == true ]]; then
        if restore_sources; then
            printf '%s\n' 'Scaffold and migration changes were rolled back.' >&2
        else
            printf '%s\n' "Source restoration failed. Restore the C# files from $ordy_staging/Backup." >&2
            exit 1
        fi
    fi
    if [[ -n "$ordy_staging" && -d "$ordy_staging" ]]; then
        if [[ ${ordy_staging%/*} != "$ordy_temp_root" || ${ordy_staging##*/} != ordycms-scaffold.* ]]; then
            printf '%s\n' 'Temporary directory is outside the scaffold workspace.' >&2
            exit 1
        fi
        rm -rf "$ordy_staging"
    fi
    exit "$ordy_exit_code"
}

check_model() {
    if "$ordy_dotnet" ef migrations has-pending-model-changes \
        --project 'src/server/OrdyCMS.Data' \
        --startup-project 'src/server/OrdyCMS.Api' \
        --context ContentDbContext \
        --no-build --no-color --prefix-output > "$ordy_staging/model-check.log" 2>&1; then
        cat "$ordy_staging/model-check.log"
        return 0
    else
        ordy_check_exit=$?
        cat "$ordy_staging/model-check.log"
        if [[ "$ordy_check_exit" -eq 1 ]] && awk '
            { sub(/\r$/, "") }
            /^error:/ {
                errors++
                if ($0 ~ /^error:[[:space:]]*Changes have been made to the model since the last migration\. Add a new migration\.$/) {
                    pending++
                }
            }
            END { exit !(errors == 1 && pending == 1) }
        ' "$ordy_staging/model-check.log"; then
            return 10
        fi
        printf '%s\n' 'EF Core model comparison failed.' >&2
        return 1
    fi
}

trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

if [[ -z "${ConnectionStrings__Content:-}" || "${ConnectionStrings__Content//[[:space:]]/}" == '' ]]; then
    printf '%s\n' 'Set ConnectionStrings__Content before scaffolding the database.' >&2
    exit 1
fi
if [[ $# -gt 1 || ! "$ordy_migration" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
    printf '%s\n' 'Usage: bash scaffold-dbcontext.sh [MigrationName]' >&2
    exit 1
fi

export DOTNET_CLI_UI_LANGUAGE=en
cd -- "$ordy_root"
"$ordy_dotnet" tool restore
ordy_temp_root=$(CDPATH= cd -- "${TMPDIR:-/tmp}" && pwd -P)
ordy_staging=$(mktemp -d "$ordy_temp_root/ordycms-scaffold.XXXXXXXX")
"$ordy_dotnet" ef dbcontext scaffold 'Name=ConnectionStrings:Content' Npgsql.EntityFrameworkCore.PostgreSQL \
    --project 'src/server/OrdyCMS.Data' \
    --startup-project 'src/server/OrdyCMS.Api' \
    --schema content \
    --context ContentDbContext \
    --context-dir "$ordy_staging/Context" \
    --output-dir "$ordy_staging/Entity" \
    --namespace OrdyCMS.Data.Entity \
    --context-namespace OrdyCMS.Data.Context \
    --no-onconfiguring

ordy_context="$ordy_staging/Context/ContentDbContext.cs"
ordy_has_entities=false
for ordy_file in "$ordy_staging"/Entity/*.cs; do
    if [[ -f "$ordy_file" ]]; then
        ordy_has_entities=true
        break
    fi
done
if [[ ! -f "$ordy_context" || "$ordy_has_entities" != true ]]; then
    printf '%s\n' 'Scaffold did not produce the content context and entities.' >&2
    exit 1
fi
awk '
    /^    public ContentDbContext\(/ {
        print "    /// <summary>"
        print "    /// ctor"
        print "    /// </summary>"
    }
    { print }
' "$ordy_context" > "$ordy_context.tmp"
mv "$ordy_context.tmp" "$ordy_context"

for ordy_directory in Context Entity Migrations; do
    ordy_target="$ordy_data/$ordy_directory"
    ordy_saved="$ordy_staging/Backup/$ordy_directory"
    mkdir -p "$ordy_saved"
    for ordy_file in "$ordy_target"/*.cs; do
        if [[ -f "$ordy_file" ]]; then
            cp -p "$ordy_file" "$ordy_saved/${ordy_file##*/}"
        fi
    done
done
mkdir -p "$ordy_staging/Backup/Snapshots"
external_snapshots > "$ordy_staging/external-snapshots.list"
while IFS= read -r -d '' ordy_file; do
    ordy_relative=${ordy_file#"$ordy_data"/}
    ordy_saved="$ordy_staging/Backup/Snapshots/$ordy_relative"
    mkdir -p "$(dirname "$ordy_saved")"
    cp -p "$ordy_file" "$ordy_saved"
done < <(external_snapshots)

ordy_rollback=true
for ordy_directory in Context Entity; do
    ordy_source="$ordy_staging/$ordy_directory"
    ordy_target="$ordy_data/$ordy_directory"
    mkdir -p "$ordy_target"
    for ordy_existing in "$ordy_target"/*.cs; do
        if [[ ! -f "$ordy_existing" ]]; then
            continue
        fi
        ordy_name=${ordy_existing##*/}
        if [[ ! -f "$ordy_source/$ordy_name" ]]; then
            rm -f "$ordy_existing"
        fi
    done
    for ordy_incoming in "$ordy_source"/*.cs; do
        if [[ -f "$ordy_incoming" ]]; then
            cp "$ordy_incoming" "$ordy_target/${ordy_incoming##*/}"
        fi
    done
done

"$ordy_dotnet" build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
if check_model; then
    ordy_rollback=false
    exit 0
else
    ordy_model_exit=$?
    if [[ "$ordy_model_exit" -ne 10 ]]; then
        exit "$ordy_model_exit"
    fi
fi

if [[ "$ordy_rebaseline" == true ]]; then
    if [[ -s "$ordy_staging/external-snapshots.list" ]]; then
        printf '%s\n' 'Move existing model snapshots into Migrations before recreating InitialContent.' >&2
        exit 1
    fi
    for ordy_file in "$ordy_data"/Migrations/*.cs; do
        if [[ -f "$ordy_file" ]]; then
            rm -f "$ordy_file"
        fi
    done
    "$ordy_dotnet" build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
fi

"$ordy_dotnet" ef migrations add "$ordy_migration" \
    --project 'src/server/OrdyCMS.Data' \
    --startup-project 'src/server/OrdyCMS.Api' \
    --context ContentDbContext \
    --output-dir Migrations \
    --no-build
if [[ ! -f "$ordy_data/Migrations/ContentDbContextModelSnapshot.cs" ]]; then
    printf '%s\n' 'EF Core did not create the model snapshot in Migrations.' >&2
    exit 1
fi
while IFS= read -r -d '' ordy_file; do
    ordy_relative=${ordy_file#"$ordy_data"/}
    if [[ ! -f "$ordy_staging/Backup/Snapshots/$ordy_relative" ]]; then
        printf '%s\n' "EF Core created a model snapshot outside Migrations: $ordy_relative" >&2
        exit 1
    fi
done < <(external_snapshots)
if [[ "$ordy_rebaseline" == true ]]; then
    complete_initial_migration
fi
"$ordy_dotnet" build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
if check_model; then
    ordy_rollback=false
else
    printf '%s\n' 'The generated migration did not capture the model changes.' >&2
    exit 1
fi
