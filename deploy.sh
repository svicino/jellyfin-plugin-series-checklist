#!/usr/bin/env bash
# Developer helper: build the plugin and copy it straight into a Jellyfin server running in a Proxmox LXC,
# then restart Jellyfin. Settings come from deploy.env (not committed):
#   DEPLOY_HOST=root@proxmox-host   # SSH target of the Proxmox host
#   DEPLOY_CT=112                   # container id running Jellyfin
#   DEPLOY_KEYFILE=/root/.jellyfin-api-key   # file in the container holding an API key (for the "is anyone watching" check)
# Refuses to restart while someone is playing something unless FORCE=1.
set -euo pipefail
cd "$(dirname "$0")"
[ -f deploy.env ] || { echo "Create deploy.env first (see the top of this script)."; exit 1; }
# shellcheck disable=SC1091
source deploy.env
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
VERSION=$(python3 -c "import json;print(json.load(open('dist/meta.json'))['version'])")
DEST=/var/lib/jellyfin/plugins/SeriesChecklist_$VERSION

dotnet build Jellyfin.Plugin.SeriesChecklist -c Release --nologo -v q
cp Jellyfin.Plugin.SeriesChecklist/bin/Release/net10.0/Jellyfin.Plugin.SeriesChecklist.dll dist/

scp -q dist/meta.json dist/Jellyfin.Plugin.SeriesChecklist.dll "$DEPLOY_HOST:/tmp/"
ssh "$DEPLOY_HOST" bash -s <<REMOTE
set -euo pipefail
playing=\$(pct exec $DEPLOY_CT -- bash -c 'curl -s -H "Authorization: MediaBrowser Token=\$(cat $DEPLOY_KEYFILE)" "http://localhost:8096/Sessions?ActiveWithinSeconds=600"' | grep -c NowPlayingItem || true)
if [ "\$playing" != "0" ] && [ "${FORCE:-0}" != "1" ]; then echo "Someone is playing something; rerun with FORCE=1 to restart anyway."; exit 1; fi
pct exec $DEPLOY_CT -- bash -c 'rm -rf /var/lib/jellyfin/plugins/SeriesChecklist_*'
pct exec $DEPLOY_CT -- mkdir -p $DEST
pct push $DEPLOY_CT /tmp/meta.json $DEST/meta.json
pct push $DEPLOY_CT /tmp/Jellyfin.Plugin.SeriesChecklist.dll $DEST/Jellyfin.Plugin.SeriesChecklist.dll
pct exec $DEPLOY_CT -- chown -R jellyfin:jellyfin $DEST
rm -f /tmp/meta.json /tmp/Jellyfin.Plugin.SeriesChecklist.dll
pct exec $DEPLOY_CT -- systemctl restart jellyfin
echo "Installed $VERSION, Jellyfin restarting."
REMOTE
