#!/bin/bash
set -euo pipefail
umask 077
cd "$(dirname "$0")"
fail() { echo "$1" >&2; exit 1; }
[[ $(uname -s) == Linux && $EUID != 0 ]] || fail 'Use o login SSH de um usuário Linux dedicado, sem root.'
python3 -c 'import sys,venv; sys.exit(sys.version_info < (3,11))' || fail 'Instale Python 3.11+ e python3-venv.'
systemctl --user show-environment >/dev/null || fail 'Entre por SSH com o usuário do serviço e confira o systemd de usuário.'
base="$HOME/.local/share/alvis-vps"
unit=alvis-vps.service
cli="$HOME/.local/bin/alvis-vps"
mkdir -p "$base/releases" "$HOME/.local/bin" "$HOME/.config/systemd/user"
chmod 700 "$base"
release=$(mktemp -d "$base/releases/host.XXXXXXXX")
cp -R mobile skills LICENSE README.md requirements.txt "$release/"
python3 -m venv "$release/venv"
"$release/venv/bin/python" -m pip install --disable-pip-version-check --only-binary=:all: -r requirements.txt
env -u PYTHONPATH -u OPUS_MOBILE_SCRIPTS PYTHONUTF8=1 "$release/venv/bin/python" "$release/mobile/vps.py" doctor
if systemctl --user is-active --quiet "$unit"; then systemctl --user stop "$unit"; fi
ln -sfnT "$release" "$base/current"
install -m 700 alvis-vps "$cli"
install -m 600 "$unit" "$HOME/.config/systemd/user/$unit"
# Preserve only the directories containing provider tools, never the SSH environment.
(
  for tool in node codex claude; do
    if file=$(type -P "$tool") && [[ "$file" == /* ]]; then dirname "$file"; fi
  done
) | paste -sd: - > "$base/bin-path"
systemctl --user daemon-reload
echo "Comando instalado em $cli"
"$cli" setup
systemctl --user enable --now "$unit"
if [[ "$(loginctl show-user "$(id -un)" -p Linger --value)" != yes ]] && ! loginctl --no-ask-password enable-linger "$(id -un)"; then
  echo 'Para continuar depois do logout e iniciar após reiniciar o VPS, peça ao administrador para executar:'
  echo "sudo loginctl enable-linger $(id -un)"
fi
"$cli" status
