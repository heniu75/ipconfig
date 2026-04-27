#!/usr/bin/env bash
# Publish the ipconfig CLI as AOT-compiled, trimmed, single-file self-contained
# binaries for one or more target RIDs, then install the matching local-host
# binary into ~/bin so it's on $PATH.
#
# Usage:
#   ./publish.sh                   # build all default RIDs
#   ./publish.sh osx-arm64         # build a single RID
#   ./publish.sh osx-arm64 linux-x64

set -uo pipefail
cd "$(dirname "$0")"

ALL_RIDS=(osx-arm64 osx-x64 linux-x64 win-x64)
INSTALL_DIR="$HOME/bin"
ARTIFACTS_DIR="./artifacts"

if [ $# -gt 0 ]; then
  RIDS=("$@")
else
  RIDS=("${ALL_RIDS[@]}")
fi

mkdir -p "$INSTALL_DIR" "$ARTIFACTS_DIR"

declare -a BUILT=()
declare -a FAILED=()

for rid in "${RIDS[@]}"; do
  echo "==> publishing $rid"
  out="$ARTIFACTS_DIR/$rid"
  rm -rf "$out"
  if dotnet publish -c Release -r "$rid" -o "$out" --nologo -v minimal; then
    BUILT+=("$rid")
  else
    echo "WARNING: publish failed for $rid (cross-compile AOT may need extra toolchain)"
    FAILED+=("$rid")
  fi
done

# Detect the host RID and install that binary if it was built.
uname_s=$(uname -s)
uname_m=$(uname -m)
case "$uname_s-$uname_m" in
  Darwin-arm64)   local_rid=osx-arm64; bin=ipconfig ;;
  Darwin-x86_64)  local_rid=osx-x64;   bin=ipconfig ;;
  Linux-x86_64)   local_rid=linux-x64; bin=ipconfig ;;
  Linux-aarch64)  local_rid=linux-arm64; bin=ipconfig ;;
  *)              local_rid=""; bin=ipconfig ;;
esac

echo
echo "Built:    ${BUILT[*]:-<none>}"
[ "${#FAILED[@]}" -gt 0 ] && echo "Failed:   ${FAILED[*]}"

if [ -z "$local_rid" ]; then
  echo "Skipping local install: unrecognized host platform $uname_s-$uname_m"
  exit 0
fi

src="$ARTIFACTS_DIR/$local_rid/$bin"
if [ ! -f "$src" ]; then
  echo "Skipping local install: $src not found (host RID $local_rid was not built)."
  exit 0
fi

dest="$INSTALL_DIR/$bin"
cp "$src" "$dest"
chmod +x "$dest"
echo "==> installed $dest"

case ":$PATH:" in
  *":$INSTALL_DIR:"*) ;;
  *)
    echo
    echo "WARNING: $INSTALL_DIR is not in your PATH."
    echo "Add this line to ~/.zshrc (or ~/.bashrc):"
    echo "    export PATH=\"\$HOME/bin:\$PATH\""
    ;;
esac
