#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
app="$root/backend/KtcZowiePanel.App"
cli="$root/backend/KtcZowiePanel.Cli"
if [[ -z "${DOTNET_BIN:-}" ]]; then
  if command -v dotnet >/dev/null 2>&1; then
    dotnet_bin="$(command -v dotnet)"
  elif [[ -x /opt/homebrew/opt/dotnet@8/bin/dotnet ]]; then
    dotnet_bin="/opt/homebrew/opt/dotnet@8/bin/dotnet"
    export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet@8/libexec}"
  else
    echo "未找到 dotnet 8 SDK，请先安装或通过 DOTNET_BIN 指定路径。" >&2
    exit 1
  fi
else
  dotnet_bin="$DOTNET_BIN"
fi

(
  cd "$root/frontend"
  if [[ ! -x node_modules/.bin/vite ]]; then npm ci --no-audit --no-fund; fi
  npm run build
)
test -s "$root/frontend/dist/index.html"
mkdir -p "$app/wwwroot"
rsync -a --delete "$root/frontend/dist/" "$app/wwwroot/"

parent="$root/dist/win-x64"
mkdir -p "$parent"
stage="$(mktemp -d "$parent/.build-XXXXXXXX")"
trap 'rm -rf "$stage"' EXIT
publish=(-c Release -r win-x64 --self-contained false -p:UseAppHost=true -p:DebugType=None -p:DebugSymbols=false)
"$dotnet_bin" publish "$app/KtcZowiePanel.App.csproj" "${publish[@]}" -o "$stage/app"
"$dotnet_bin" publish "$cli/KtcZowiePanel.Cli.csproj" "${publish[@]}" -o "$stage/cli"

# An apphost contains its managed DLL name. Rename only the executable if the CLI uses its project name.
if [[ ! -f "$stage/cli/KtcZDeckCli.exe" ]]; then
  mv "$stage/cli/KtcZowiePanel.Cli.exe" "$stage/cli/KtcZDeckCli.exe"
fi
rsync -a "$stage/cli/" "$stage/app/"
for asset in KtcZDeck.exe KtcZDeckCli.exe KtcZDeck.runtimeconfig.json KtcZowiePanel.Core.dll wwwroot/index.html; do
  test -s "$stage/app/$asset"
done
mkdir -p "$parent/KtcZDeck"
rsync -a --delay-updates --delete-after "$stage/app/" "$parent/KtcZDeck/"
echo "Windows 发布目录：$parent/KtcZDeck/"
