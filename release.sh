#!/usr/bin/env bash
# Build a release zip and add its version to manifest.json (the Jellyfin plugin repository file).
# Usage: ./release.sh   (version and changelog come from dist/meta.json)
# Then: commit, push, and `gh release create v<version> release/<zip>` so the manifest's download URL exists.
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
REPO=svicino/jellyfin-plugin-series-checklist
VERSION=$(python3 -c "import json;print(json.load(open('dist/meta.json'))['version'])")
ZIP=series-checklist_$VERSION.zip

dotnet build Jellyfin.Plugin.SeriesChecklist -c Release --nologo -v q
mkdir -p release && rm -f "release/$ZIP"
cp Jellyfin.Plugin.SeriesChecklist/bin/Release/net10.0/Jellyfin.Plugin.SeriesChecklist.dll dist/
python3 -c "import sys,zipfile; z=zipfile.ZipFile(sys.argv[1],'w',zipfile.ZIP_DEFLATED); [z.write('dist/'+f,f) for f in ('Jellyfin.Plugin.SeriesChecklist.dll','meta.json')]" "release/$ZIP"

python3 - "$VERSION" "$ZIP" "$REPO" <<'PY'
import hashlib, json, sys
version, zipname, repo = sys.argv[1:]
meta = json.load(open('dist/meta.json'))
checksum = hashlib.md5(open('release/' + zipname, 'rb').read()).hexdigest()
try:
    manifest = json.load(open('manifest.json'))
except FileNotFoundError:
    manifest = [{}]
plugin = manifest[0]
plugin.update({k: meta[k] for k in ('guid', 'name', 'description', 'overview', 'owner', 'category')})
plugin.setdefault('imageUrl', '')
entry = {
    'version': version,
    'changelog': meta['changelog'],
    'targetAbi': meta['targetAbi'],
    'sourceUrl': f'https://github.com/{repo}/releases/download/v{version}/{zipname}',
    'checksum': checksum,
    'timestamp': meta['timestamp'],
}
plugin['versions'] = [entry] + [v for v in plugin.get('versions', []) if v['version'] != version]
json.dump(manifest, open('manifest.json', 'w'), indent=2)
open('manifest.json', 'a').write('\n')
print('release/' + zipname, checksum)
PY
