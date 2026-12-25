#!/usr/bin/env bash
# Publishes the code of the private repository (where the work is done) to the public one: its master, its tags and the release of
# one tag. The private repository stays as it is; only a copy of it in a temporary folder is rewritten.
#
# Usage: publish-public.sh [--dry-run] <tag vX.Y.Z>
#
# What it does, in this order:
#   1. clones master (and the tags in it) of the private repository into a temporary folder;
#   2. checks the release of the tag in the private repository: the package must match its checksum (nothing is pushed otherwise);
#   3. rewrites the copy: the e-mail addresses of every author and committer become the address of the owner, and CLAUDE.md and
#      avalonia-logo.ico are removed from the whole history. The rewrite is deterministic, so the commits that were published before
#      keep their hashes and a later publication only adds the new ones;
#   4. pushes master and the tags to the public repository, never with force and all or nothing (a publication that cannot be a
#      fast-forward is refused);
#   5. copies the release of the tag (package, checksum, notes) to the public repository, unless it is there already.
# With --dry-run nothing is pushed and no release is made: it says what it would do (the release is downloaded and checked).
#
# The repositories: the private one is the origin of this repository (its name ends with -dev), the public one has the same name
# without -dev. PUBLISH_SOURCE_URL and PUBLISH_TARGET_URL replace them (the tests use them). gh must be logged in.

set -euo pipefail

OWNER_EMAIL="sergos@sergos.ch"

usage() { echo "usage: publish-public.sh [--dry-run] <tag vX.Y.Z>" >&2; }

die() {
  echo "error: $*" >&2
  exit 1
}

# slug URL: owner/name of a repository, from an address like git@host:owner/name.git or https://host/owner/name.git
slug() {
  local url="${1%/}"
  url="${url%.git}"
  local name="${url##*[/:]}"
  url="${url%[/:]*}"
  echo "${url##*[/:]}/$name"
}

dry_run=false
tag=""
for arg in "$@"; do
  case "$arg" in
    --dry-run) dry_run=true ;;
    -*) usage; die "the option '$arg' is not known." ;;
    *)
      if [ -n "$tag" ]; then usage; die "only one tag can be published."; fi
      tag="$arg"
      ;;
  esac
done
if [ -z "$tag" ]; then usage; die "the tag is missing."; fi
if ! [[ $tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]]; then die "the tag '$tag' is not vX.Y.Z."; fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source_url="${PUBLISH_SOURCE_URL:-$(git -C "$here" remote get-url origin)}"
if [ -n "${PUBLISH_TARGET_URL:-}" ]; then
  target_url="$PUBLISH_TARGET_URL"
else
  base="${source_url%/}"
  base="${base%.git}"
  if [[ $base != *-dev ]]; then
    die "the name of the private repository ($source_url) does not end with -dev, so the public one cannot be worked out; set PUBLISH_TARGET_URL."
  fi
  target_url="${base%-dev}.git"
fi
src_slug="$(slug "$source_url")"
dst_slug="$(slug "$target_url")"
if [ "$src_slug" = "$dst_slug" ]; then
  die "the private and the public repository are the same ($src_slug); nothing was done."
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
repo="$work/repo"

echo "source: $source_url"
echo "target: $target_url"

# 1. A fresh clone: only master and the tags in it, whatever the local repository looks like.
git clone --quiet --single-branch --branch master "$source_url" "$repo"
git -C "$repo" remote remove origin
# Only the tags in the history of master are published. A clone from a local folder brings the tags of the other branches too.
for other_tag in $(git -C "$repo" tag --no-merged master); do
  git -C "$repo" tag -d "$other_tag" > /dev/null
done
if ! git -C "$repo" rev-parse -q --verify "refs/tags/$tag^{commit}" > /dev/null; then
  die "the tag $tag is not in master of $source_url."
fi

# 2. The release of the tag, checked before anything is pushed.
copy_release=true
if gh release view "$tag" --repo "$dst_slug" > /dev/null 2>&1; then
  echo "release $tag: already in $dst_slug, it is not copied."
  copy_release=false
else
  release="$work/release"
  gh release download "$tag" --repo "$src_slug" --dir "$release" > /dev/null \
    || die "the release $tag of $src_slug cannot be downloaded."
  shopt -s nullglob
  packages=("$release"/*.pkg)
  sums=("$release"/*.sha256)
  shopt -u nullglob
  if [ "${#packages[@]}" -ne 1 ] || [ "${#sums[@]}" -ne 1 ]; then
    die "the release $tag must have one package and one checksum file."
  fi
  (cd "$release" && shasum -a 256 -c "$(basename "${sums[0]}")" > /dev/null 2>&1) \
    || die "the package of the release $tag does not match its checksum."
  title="$(gh release view "$tag" --repo "$src_slug" --json name --jq .name)"
  gh release view "$tag" --repo "$src_slug" --json body --jq .body > "$work/notes.md"
fi

# 3. The rewrite.
if ! FILTER_BRANCH_SQUELCH_WARNING=1 git -C "$repo" filter-branch -f \
    --env-filter "export GIT_AUTHOR_EMAIL='$OWNER_EMAIL' GIT_COMMITTER_EMAIL='$OWNER_EMAIL'" \
    --index-filter 'git rm -q --cached --ignore-unmatch -- CLAUDE.md
      git ls-files | grep -E "(^|/)avalonia-logo\.ico$" | while IFS= read -r f; do git rm -q --cached -- "$f"; done
      true' \
    --tag-name-filter cat -- --branches --tags > "$work/filter.log" 2>&1; then
  cat "$work/filter.log" >&2
  die "the history could not be rewritten."
fi
rm -rf "$repo/.git/refs/original"

# What was meant is checked, not assumed: no other address and none of the two files may be left. (The address of the tagger of an
# annotated tag is not rewritten by the filter of the commits, so it is only checked.)
tagger_emails="$(git -C "$repo" for-each-ref refs/tags --format='%(taggeremail)' | sort -u | grep -vxF -e '' -e "<$OWNER_EMAIL>" || true)"
if [ -n "$tagger_emails" ]; then die "a tag has a tagger with another address than the owner's; nothing was pushed."; fi
others="$(git -C "$repo" log --all --format='%ae%n%ce' | sort -u | grep -vxF "$OWNER_EMAIL" || true)"
if [ -n "$others" ]; then die "the rewrite left other addresses in the history; nothing was pushed."; fi
if git -C "$repo" rev-list --objects --all | grep -qE ' (CLAUDE\.md|(.*/)?avalonia-logo\.ico)$'; then
  die "the rewrite left CLAUDE.md or avalonia-logo.ico in the history; nothing was pushed."
fi

# 4. What is new, and the push.
if ! remote_master="$(git ls-remote "$target_url" refs/heads/master)"; then
  die "the public repository $target_url cannot be read."
fi
remote_master="${remote_master%%[[:space:]]*}"
if [ -z "$remote_master" ]; then
  new_commits="$(git -C "$repo" rev-list --count master)"
else
  if ! git -C "$repo" merge-base --is-ancestor "$remote_master" master 2> /dev/null; then
    die "master of the public repository has commits that the rewritten history does not contain; the script never forces, so nothing was pushed."
  fi
  new_commits="$(git -C "$repo" rev-list --count "$remote_master..master")"
fi
if ! remote_refs="$(git ls-remote --tags "$target_url")"; then
  die "the public repository $target_url cannot be read."
fi
remote_tags="$(printf '%s\n' "$remote_refs" | sed -n 's|^[0-9a-f]*[[:space:]]refs/tags/||p')"
new_tags=""
for t in $(git -C "$repo" tag --sort=version:refname); do
  if ! printf '%s\n' "$remote_tags" | grep -qxF -- "$t"; then new_tags="$new_tags $t"; fi
done
new_tags="${new_tags# }"
echo "new commits on master: $new_commits"
echo "new tags: ${new_tags:-none}"

push_options=(--quiet --atomic)
if $dry_run; then push_options+=(--dry-run); fi
git -C "$repo" push "${push_options[@]}" "$target_url" refs/heads/master:refs/heads/master 'refs/tags/*:refs/tags/*' \
  || die "git refused the push (the script never forces); nothing was published."

# 5. The release.
if $copy_release; then
  if $dry_run; then
    echo "release $tag: would be copied to $dst_slug (the package matches its checksum)."
  else
    gh release create "$tag" "${packages[0]}" "${sums[0]}" \
      --repo "$dst_slug" --title "$title" --notes-file "$work/notes.md" --latest --verify-tag > /dev/null
    echo "release $tag: copied to $dst_slug."
  fi
fi

if $dry_run; then
  echo "dry run: nothing was pushed and no release was made."
else
  echo "published $tag to $dst_slug."
fi
