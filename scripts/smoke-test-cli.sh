#!/usr/bin/env bash
# Runs the unpacked command-line runner (the Invoklet-Cli-<rid>.zip release archive) the way a user
# would: through its native launcher, against the .NET SDK on PATH. Checks that the runtime library
# the scripts compile against is in the archive, that a sample compiles with --compile-only and runs,
# and that the exit codes are the documented ones: 0 on success, 2 for a compile error, the script's
# own code after Environment.Exit.
#
# Usage: smoke-test-cli.sh <unpacked-cli-folder> <samples-folder>
set -euo pipefail

if [[ $# -ne 2 ]]; then
    echo "usage: $0 <unpacked-cli-folder> <samples-folder>" >&2
    exit 2
fi

cli_dir=$1
samples=$2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

fail() { echo "::error::CLI smoke test: $*" >&2; exit 1; }

cli="$cli_dir/invoklet"
[[ -f "$cli.exe" ]] && cli="$cli.exe"
[[ -x "$cli" ]] || fail "no executable launcher at $cli"
[[ -f "$cli_dir/Invoklet.Runtime.dll" ]] || fail "Invoklet.Runtime.dll is missing from the archive"

# Runs the CLI, expects the given exit code; its standard output is left in $work/out.
expect() {
    local code=$1; shift
    local actual=0
    "$cli" "$@" > "$work/out" 2> "$work/err" || actual=$?
    if [[ $actual -ne $code ]]; then
        cat "$work/out" "$work/err" >&2
        fail "'invoklet $*' exited with $actual, expected $code"
    fi
    echo "ok: invoklet $* -> $actual"
}

expect 0 --version
expect 0 --compile-only "$samples/csharp/getting-started/program-kind.inv"
expect 0 "$samples/csharp/getting-started/quick-start.inv"
grep -q "Hello from Invoklet!" "$work/out" || { cat "$work/out" >&2; fail "quick-start.inv printed no greeting"; }

script() {
    printf -- '---\nversion: "1.0"\nlanguage: csharp\ntargetSdk: latest\nkind: Statements\n---\n\n```csharp run\n%s\n```\n' "$1" > "$work/$2"
}
script 'Console.WriteLine(undefinedName);' broken.inv
expect 2 "$work/broken.inv"
script 'Environment.Exit(3);' exit-code.inv
expect 3 "$work/exit-code.inv"
