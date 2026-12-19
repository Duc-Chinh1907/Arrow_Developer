#!/usr/bin/env bash
# Publishes the .vsix files of one version to the VS Code Marketplace, one platform at a time (P12 §6).
#   publish-marketplace.sh <version> <folder with arrow-vscode-<version>-<target>.vsix>
# Environment: VSCE_PAT (Azure DevOps token, scope Marketplace > Manage). DRY_RUN=1 checks and prints, publishes nothing.
#
# Why one at a time and checked (v0.4.0, 19/12/2026): vsce published the 3 files in 15 s and reported each one as
# published, but only the first platform appeared; windows and linux had to be uploaded by hand. Each file now waits until
# the Marketplace serves its platform, a platform it already serves is skipped (so the workflow can be run again), and a
# platform still missing after WAIT_SECONDS fails the job.
set -euo pipefail

version="$1"
folder="$2"
publisher=$(node -p "require('./extensions/vscode/package.json').publisher")
name=$(node -p "require('./extensions/vscode/package.json').name")
wait_seconds="${WAIT_SECONDS:-900}"

# 200 when the Marketplace serves this platform of this version; reads one byte, not the 35 MB package.
served() {
  local code
  code=$(curl -sL -r 0-0 -o /dev/null -w '%{http_code}' --max-time 30 \
    "https://marketplace.visualstudio.com/_apis/public/gallery/publishers/$publisher/vsextensions/$name/$version/vspackage?targetPlatform=$1" || true)
  [ "$code" = 200 ] || [ "$code" = 206 ]
}

# Exactly these names: a glob such as arrow-vscode-0.4.0-* would also take arrow-vscode-0.4.0-rc.2-*.
files=()
for target in win32-x64 linux-x64 darwin-arm64; do
  [ -f "$folder/arrow-vscode-$version-$target.vsix" ] && files+=("$folder/arrow-vscode-$version-$target.vsix")
done
[ ${#files[@]} -gt 0 ] || { echo "::error::no arrow-vscode-$version-<target>.vsix in $folder"; exit 1; }
missing=()
for file in "${files[@]}"; do
  target=$(basename "$file" .vsix)
  target=${target#arrow-vscode-"$version"-}
  if served "$target"; then
    echo "$publisher.$name $version ($target): already on the Marketplace, skipped"
    continue
  fi
  if [ "${DRY_RUN:-}" = 1 ]; then
    echo "$publisher.$name $version ($target): would publish $file"
    continue
  fi
  if [ -z "${VSCE_PAT:-}" ]; then
    echo "::error::the secret VSCE_PAT is not set; upload $(basename "$file") from the GitHub Release by hand (Marketplace > $publisher > ... > Update)"
    missing+=("$target")
    continue
  fi
  npx --yes @vscode/vsce@3 publish --packagePath "$file" --skip-duplicate
  echo "Waiting for the Marketplace to serve $target (at most ${wait_seconds} s)…"
  deadline=$((SECONDS + wait_seconds))
  until served "$target"; do
    if [ "$SECONDS" -ge "$deadline" ]; then
      echo "::error::$target was published but the Marketplace does not serve it after ${wait_seconds} s; check the publisher page, or upload $(basename "$file") by hand"
      missing+=("$target")
      break
    fi
    sleep 30
  done
  served "$target" && echo "$publisher.$name $version ($target): served"
done

[ ${#missing[@]} -eq 0 ] || exit 1
