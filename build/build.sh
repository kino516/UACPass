#!/usr/bin/env bash
# UACPass build (bash wrapper around Roslyn csc)
#   bash build/build.sh        -> dist/UACPass.exe       (requireAdministrator)
#   bash build/build.sh dev    -> dist/UACPass.dev.exe   (asInvoker, 仅调试 UI)
set -euo pipefail

MODE="${1:-release}"
OUTNAME="${2:-}"

ROOT="/d/Deepseek/Github/UACPass"
TOOLS="/d/AI Tools/roslyn/roslyn/tasks/net472"
REF_WIN='D:\AI Tools\roslyn\ref48\build\.NETFramework\v4.8'
PROJ_WIN='D:\Deepseek\Github\UACPass'

CSC="$TOOLS/csc.exe"
[ -f "$CSC" ] || { echo "missing csc.exe"; exit 1; }

if [ "$MODE" = "dev" ]; then
  MANIFEST_WIN="$PROJ_WIN\\build\\app.dev.manifest"
  OUT_WIN="$PROJ_WIN\\dist\\UACPass.dev.exe"
else
  MANIFEST_WIN="$PROJ_WIN\\build\\app.manifest"
  if [ -n "$OUTNAME" ]; then
    OUT_WIN="$PROJ_WIN\\dist\\$OUTNAME"
  else
    OUT_WIN="$PROJ_WIN\\dist\\UACPass.exe"
  fi
fi

mkdir -p "$ROOT/dist" "$ROOT/build/obj"

RSP="$ROOT/build/obj/build.rsp"
: > "$RSP"

{
  echo '/nologo'
  echo '/target:winexe'
  echo '/platform:anycpu'
  echo '/nostdlib+'
  echo '/optimize+'
  echo '/debug-'
  echo '/warn:2'
  echo '/langversion:latest'
  echo "/lib:\"$REF_WIN\""
  for a in mscorlib System System.Core System.Xml System.Windows.Forms System.Drawing \
            System.Runtime.Serialization System.Web.Extensions \
            WindowsBase PresentationCore PresentationFramework System.Xaml; do
    echo "/r:\"$REF_WIN\\$a.dll\""
  done
  echo "/win32manifest:\"$MANIFEST_WIN\""
  echo "/win32icon:\"$PROJ_WIN\\build\\app.ico\""
  echo "/out:\"$OUT_WIN\""
  find "$ROOT/src" -name '*.cs' -type f | sort | while read -r f; do
    w=$(echo "$f" | sed 's|^/d/|D:/|; s|/|\\|g')
    echo "\"$w\""
  done
} >> "$RSP"

echo ">> csc [$MODE]"
cd "$ROOT/build/obj"
"$CSC" "@build.rsp"
cd "$ROOT"
echo ">> ok"
ls -la "$ROOT/dist/"
