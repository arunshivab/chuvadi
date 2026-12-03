#!/usr/bin/env bash
# Fetches the third-party test corpora at pinned commits, for tests only (D-437, D-443). Nothing fetched here is ever
# committed or shipped. Used by ci.yml's third-party-corpus job, and runnable by hand:
#
#   bash tools/ci/fetch-corpora.sh <empty folder>
#
# Each source is a shallow, blob-filtered fetch of one commit by its SHA, with only the folder the tests read.
# Licences (test-only use):
#   Apache POI test-data/hsmf               Apache-2.0  (Chuvadi.Mail.Mapi PoiCorpusTests)
#   msoffcrypto-tool tests                  MIT         (Chuvadi.Internal real-file tests, Chuvadi.Sheets.Legacy)
#   rarfile test/files                      ISC         (Chuvadi.Zip.Rar RarCorpusTests)
#   commons-compress src/test/resources     Apache-2.0  (Chuvadi.Zip.SevenZip SevenZipCorpusTests)
set -euo pipefail

dest="${1:?usage: fetch-corpora.sh <empty folder>}"
mkdir -p "$dest"

fetch() {
  local name="$1" url="$2" sha="$3"; shift 3
  local dir="$dest/$name"
  git init -q "$dir"
  git -C "$dir" remote add origin "$url"
  git -C "$dir" sparse-checkout set --no-cone "$@"
  git -C "$dir" fetch -q --depth 1 --filter=blob:none origin "$sha"
  git -C "$dir" checkout -q FETCH_HEAD
  local got
  got="$(git -C "$dir" rev-parse HEAD)"
  if [ "$got" != "$sha" ]; then echo "$name: got $got, expected $sha" >&2; exit 1; fi
  echo "$name: $sha, $(git -C "$dir" ls-files | wc -l) files"
}

fetch poi              https://github.com/apache/poi.git                71f6ef22eee40fa27666165e43d410983cf6100e '/test-data/hsmf/'
fetch msoffcrypto-tool https://github.com/nolze/msoffcrypto-tool.git    bdb71ea5dfbdee2f3cd86f8852e74be7a6f15667 '/tests/'
fetch rarfile          https://github.com/markokr/rarfile.git           d2f7df6fc843dae356fd6b0a85971dc36fd6e757 '/test/files/'
fetch commons-compress https://github.com/apache/commons-compress.git   d890d5834a5155de14cc60d7ec6e6ec1cc08ac8d '/src/test/resources/'
