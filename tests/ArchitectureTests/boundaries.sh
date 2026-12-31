#!/usr/bin/env bash
# Builds throwaway projects to prove that allowed references pass and forbidden ones fail. TC-MAINT-001
# Cases are independent, each in its own folder, and run a few at a time.
set -u
root="$(cd "$(dirname "$0")/../.." && pwd)"
tmp="$root/backend/src/_boundarytest"
cleanup() { for _ in 1 2 3 4 5; do rm -rf "$tmp" 2>/dev/null && return; sleep 1; done; echo "could not remove $tmp" >&2; }
trap cleanup EXIT
cleanup; mkdir -p "$tmp"

proj() { # case folder, name, item, references...
  local dir="$1/$2" n="$2" item="$3"; shift 3
  mkdir -p "$dir"
  { echo '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>'
    for r in "$@"; do
      if [ "$item" = PackageReference ]; then echo "<PackageReference Include=\"$r\" />"
      else echo "<ProjectReference Include=\"../$r/$r.csproj\" />"; fi
    done
    echo '</ItemGroup></Project>'; } > "$dir/$n.csproj"
}
expect() { # case number, description, expected (ok|PZxxxx), name, item, references...
  local c="$tmp/$1" d="$2" want="$3" n="$4" item="$5"; shift 5
  if [ "$item" = ProjectReference ]; then for r in "$@"; do proj "$c" "$r" ProjectReference; done; fi
  proj "$c" "$n" "$item" "$@"
  local out rc; out="$(dotnet build "$c/$n/$n.csproj" --nologo 2>&1)"; rc=$?
  if { [ "$want" = ok ] && [ $rc -eq 0 ]; } || { [ "$want" != ok ] && [ $rc -ne 0 ] && grep "error $want:" <<<"$out" | grep -qF "$n.csproj]"; }; then
    echo "PASS $d"
  else echo "FAIL $d"; grep -m3 error <<<"$out"; fi > "$c.result"
}
i=0
run() { i=$((i+1)); expect "$i" "$@" & [ $((i % 4)) -ne 0 ] || wait; }
P=ProjectReference
run "application uses domain"      ok     protectZ.application $P protectZ.domain
run "api uses application"         ok     protectZ.api         $P protectZ.application
run "domain uses application"      PZ0002 protectZ.domain      $P protectZ.application
run "domain uses api"              PZ0002 protectZ.domain      $P protectZ.api
run "application uses api"         PZ0002 protectZ.application $P protectZ.api
run "domain uses a package"        PZ0003 protectZ.domain      PackageReference Npgsql.EntityFrameworkCore.PostgreSQL
run "project outside the layers"   PZ0001 Helpers              $P
wait
cat "$tmp"/*.result
pass=$(cat "$tmp"/*.result | grep -c '^PASS')
echo "$pass passed, $((i - pass)) failed"
[ "$pass" -eq "$i" ]
