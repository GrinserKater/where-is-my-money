#!/usr/bin/env bash
# Makes the installer package of the app bundle, and the file with its checksum (macOS only: pkgbuild).
#
# Usage: build-pkg.sh <path to "Where is My Money.app"> <version X.Y.Z> <output folder>
#
# The package installs the app into /Applications, always replaces the app that is there (a version check would keep a newer
# or the same one) and is not relocatable (the installer would otherwise update any copy of the app that it finds on the disk,
# a downloaded one included). It is neither signed nor notarized; the app inside has the ad-hoc signature of the build.
# Output: Where-is-My-Money-<version>-macos-arm64.pkg and the same name with .sha256 (`shasum -a 256 -c` checks it in the folder).

set -euo pipefail

if [ $# -ne 3 ]; then
  echo "usage: build-pkg.sh <app bundle> <version X.Y.Z> <output folder>" >&2
  exit 1
fi

app="$1"
version="$2"
out="$3"

if [ ! -d "$app" ]; then
  echo "error: the app bundle '$app' does not exist." >&2
  exit 1
fi
if ! [[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "error: the version '$version' is not X.Y.Z." >&2
  exit 1
fi

name="Where-is-My-Money-$version-macos-arm64.pkg"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# A copy, so that the app and its folder stay as they were; ditto keeps the permissions, the links and the signature.
mkdir "$work/root"
ditto "$app" "$work/root/$(basename "$app")"

pkgbuild --analyze --root "$work/root" "$work/components.plist" > /dev/null
/usr/libexec/PlistBuddy -c "Set :0:BundleIsRelocatable false" "$work/components.plist"
/usr/libexec/PlistBuddy -c "Set :0:BundleIsVersionChecked false" "$work/components.plist"

mkdir -p "$out"
pkgbuild \
  --root "$work/root" \
  --component-plist "$work/components.plist" \
  --identifier "io.github.grinserkater.whereismymoney.pkg" \
  --version "$version" \
  --install-location "/Applications" \
  "$out/$name" > /dev/null

(cd "$out" && shasum -a 256 "$name" > "$name.sha256")

echo "$name"
echo "$name.sha256"
