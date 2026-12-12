#!/usr/bin/env bash
# Plans the release that a merged pull request makes (the rules are in the README, "Versioning").
#
# Input (environment):
#   PR_TITLE    the title of the pull request
#   PR_BODY     its description
#   TAGS        the tags of the repository, one per line (default: `git tag --list`)
#   NOTES_FILE  where to write the notes of the release (default: release-notes.md)
#
# Output: lines key=value on the standard output (the format of $GITHUB_OUTPUT):
#   release=false                              when the pull request makes no release
#   release=true, version=X.Y.Z, tag=vX.Y.Z   when it does (the notes are in NOTES_FILE)
# Exit code 1, a message on the standard error and no output when the description does not fit the title.
#
# The title and the description are text: they are never evaluated, only read from the environment.

set -euo pipefail

title="${PR_TITLE-}"
body="${PR_BODY-}"
notes_file="${NOTES_FILE:-release-notes.md}"

if [ "${TAGS+set}" = "set" ]; then
  tags="$TAGS"
else
  tags="$(git tag --list)"
fi

# Only feat:, fix: and perf: make a release (with an optional scope, and ! after them for a breaking change).
title_pattern='^(feat|fix|perf)(\([^)]*\))?(!)?:[[:space:]]*(.*)$'
if ! [[ $title =~ $title_pattern ]]; then
  echo "release=false"
  exit 0
fi
type="${BASH_REMATCH[1]}"
bang="${BASH_REMATCH[3]}"
rest="${BASH_REMATCH[4]}"
rest="${rest%"${rest##*[![:space:]]}"}"

breaking=false
if [ "$bang" = "!" ] || [[ $title == *BREAKING* ]]; then
  breaking=true
fi

# The latest version is the highest tag vX.Y.Z (a pre-release such as v1.2.0-rc.1 and any other tag is no version).
latest="$(printf '%s\n' "$tags" \
  | sed -n 's/^v\([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\)$/\1/p' \
  | sort -t. -k1,1n -k2,2n -k3,3n \
  | tail -n 1)"
latest="${latest:-0.0.0}"
IFS=. read -r major minor patch <<< "$latest"

if [ "$breaking" = true ]; then
  major=$((major + 1)); minor=0; patch=0
elif [ "$type" = "feat" ]; then
  minor=$((minor + 1)); patch=0
else
  patch=$((patch + 1))
fi
version="$major.$minor.$patch"

# The lines of a section of the description (## Heading), without the blank lines before them (the ones after them are dropped
# by the command substitution that reads them) and without the lines that close an issue ("Closes #12").
section() {
  printf '%s\n' "$body" | tr -d '\r' | awk -v want="$1" '
    BEGIN { want = tolower(want) }
    /^##[[:space:]]/ {
      heading = $0
      sub(/^##[[:space:]]+/, "", heading)
      sub(/[[:space:]]+$/, "", heading)
      inside = (tolower(heading) == want)
      next
    }
    inside && tolower($0) ~ /^(closes|fixes|resolves)[[:space:]]+#[0-9]+[[:space:]]*$/ { next }
    inside { print }
  ' | awk 'NF { started = 1 } started'
}

summary="$(section "Summary")"
if [ -z "$summary" ]; then
  summary="- $rest"
fi
breaking_text="$(section "Breaking changes")"

if [ "$breaking" = true ] && [ -z "$breaking_text" ]; then
  echo "error: the title says this is a breaking change, so the description needs a '## Breaking changes' section that says what breaks." >&2
  exit 1
fi
if [ "$breaking" = false ] && [ -n "$breaking_text" ]; then
  echo "error: the description has a '## Breaking changes' section, but the title does not say this is a breaking change (feat!: or BREAKING)." >&2
  exit 1
fi

{
  printf '## What changed\n\n%s\n' "$summary"
  if [ "$breaking" = true ]; then
    printf '\n## Breaking changes\n\n%s\n' "$breaking_text"
  fi
} > "$notes_file"

printf 'release=true\nversion=%s\ntag=v%s\n' "$version" "$version"
