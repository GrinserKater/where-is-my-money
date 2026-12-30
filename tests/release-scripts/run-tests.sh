#!/usr/bin/env bash
# Tests of the scripts that make a release (.github/scripts): plain bash, no test framework.
# Run it from anywhere: tests/release-scripts/run-tests.sh
# The tests of build-pkg.sh need macOS (pkgbuild, pkgutil) and are skipped elsewhere.

set -u

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPTS="$HERE/../../.github/scripts"
PLAN="$SCRIPTS/plan-release.sh"
BUILD_PKG="$SCRIPTS/build-pkg.sh"

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

PASSED=0
FAILED=0
CURRENT=""

fail() {
  FAILED=$((FAILED + 1))
  echo "FAIL: $CURRENT: $1"
}

pass() { PASSED=$((PASSED + 1)); }

# ── plan-release.sh ──────────────────────────────────────────────────────────────────────

CODE=0

# run_plan TITLE BODY TAGS: runs the script in an empty folder; the result is in $CODE, $WORK/out, $WORK/err and $WORK/notes.md
run_plan() {
  rm -f "$WORK/out" "$WORK/err" "$WORK/notes.md"
  ( cd "$WORK" && PR_TITLE="$1" PR_BODY="$2" TAGS="$3" NOTES_FILE="$WORK/notes.md" "$PLAN" ) >"$WORK/out" 2>"$WORK/err"
  CODE=$?
}

expect_line() {
  if grep -Fxq -- "$1" "$WORK/out"; then pass; else fail "the output has no line '$1' (the output was: $(tr '\n' '|' < "$WORK/out"))"; fi
}

expect_code() {
  if [ "$CODE" -eq "$1" ]; then pass; else fail "the exit code is $CODE, not $1 (stderr: $(cat "$WORK/err"))"; fi
}

expect_no_output() {
  if [ ! -s "$WORK/out" ]; then pass; else fail "there is output: $(tr '\n' '|' < "$WORK/out")"; fi
}

expect_error_mentions() {
  if grep -Fq -- "$1" "$WORK/err"; then pass; else fail "the error does not mention '$1' (stderr: $(cat "$WORK/err"))"; fi
}

expect_notes() {
  printf '%s\n' "$1" > "$WORK/expected.md"
  if diff -q "$WORK/expected.md" "$WORK/notes.md" >/dev/null 2>&1; then pass
  else fail "the notes differ:"$'\n'"$(diff "$WORK/expected.md" "$WORK/notes.md" 2>&1)"; fi
}

expect_no_notes() {
  if [ ! -e "$WORK/notes.md" ]; then pass; else fail "the notes were written"; fi
}

# release TITLE TAGS EXPECTED_VERSION: a title that makes a release of that version (no body: the title is the whole note)
expect_release() {
  CURRENT="$1"
  run_plan "$1" "" "$2"
  expect_code 0
  expect_line "release=true"
  expect_line "version=$3"
  expect_line "tag=v$3"
}

expect_no_release() {
  CURRENT="no release for '$1'"
  run_plan "$1" "" "v1.1.8"
  expect_code 0
  expect_line "release=false"
  expect_no_notes
}

TAGS='v1.0
v1.1.7
v1.1.8'

# The level comes from the title.
expect_release "fix: Stop the crash"                "$TAGS" "1.1.9"
expect_release "perf: Make the list quick"          "$TAGS" "1.1.9"
expect_release "feat: Add the CSV import"           "$TAGS" "1.2.0"
expect_release "fix(ui): Stop the crash"            "$TAGS" "1.1.9"
expect_release "feat(import): Add the CSV import"   "$TAGS" "1.2.0"
expect_release "fix:Stop the crash"                 "$TAGS" "1.1.9"

# A breaking change needs its section; with it the level is MAJOR.
CURRENT="feat! with the section"
run_plan "feat!: Drop the old import" $'## Summary\n\n- The import is gone.\n\n## Breaking changes\n\nThe old JSON import was removed.' "$TAGS"
expect_code 0
expect_line "release=true"
expect_line "version=2.0.0"
expect_notes $'## What changed\n\n- The import is gone.\n\n## Breaking changes\n\nThe old JSON import was removed.'

CURRENT="fix! with the section"
run_plan "fix!: Change the file format" $'## Summary\n\n- The format changed.\n\n## Breaking changes\n\nOld files are not read.' "$TAGS"
expect_code 0
expect_line "version=2.0.0"

CURRENT="BREAKING in the title with the section"
run_plan "feat: BREAKING new data folder" $'## Summary\n\n- A new folder.\n\n## Breaking changes\n\nMove the data.' "$TAGS"
expect_code 0
expect_line "version=2.0.0"

CURRENT="a breaking title without the section"
run_plan "feat!: Drop the old import" $'## Summary\n\n- The import is gone.' "$TAGS"
expect_code 1
expect_no_output
expect_error_mentions "Breaking changes"

CURRENT="a breaking title with an empty section"
run_plan "feat!: Drop the old import" $'## Summary\n\n- The import is gone.\n\n## Breaking changes\n\n' "$TAGS"
expect_code 1
expect_no_output

CURRENT="a section of a change that is not breaking"
run_plan "fix: Stop the crash" $'## Summary\n\n- Fixed.\n\n## Breaking changes\n\nNothing really.' "$TAGS"
expect_code 1
expect_no_output
expect_error_mentions "Breaking changes"

# Everything else makes no release.
for title in "chore: Tidy up" "docs: Fix a typo" "test: Add a test" "refactor: Split a class" "ci: Add a workflow" \
             "build: Update a package" "style: Format the code" "Update the readme" "Merge branch 'x'" "" \
             "Fix: Stop the crash" "FEAT: Add a thing" "chore!: Drop a script" "chore: BREAKING nothing" "fixes: Stop the crash" \
             "feature: Add a thing" "fix Stop the crash"; do
  expect_no_release "$title"
done

# The versions are compared as numbers, a pre-release is not the latest, and nothing before the first tag starts from 0.
CURRENT="the patch number is compared as a number"
run_plan "fix: Stop the crash" "" $'v1.1.9\nv1.1.10\nv1.1.8'
expect_line "version=1.1.11"

CURRENT="the major number counts most"
run_plan "fix: Stop the crash" "" $'v1.5.0\nv2.0.0\nv1.9.9'
expect_line "version=2.0.1"

CURRENT="a tag that only holds a version is no version"
run_plan "fix: Stop the crash" "" $'xv9.9.9\nrelease-v9.9.9'
expect_line "version=0.0.1"

CURRENT="1.10.0 is later than 1.9.0 and 1.2.0"
run_plan "fix: Stop the crash" "" $'v1.9.0\nv1.10.0\nv1.2.0'
expect_line "version=1.10.1"

CURRENT="a pre-release tag is skipped"
run_plan "fix: Stop the crash" "" $'v1.1.8\nv1.2.0-rc.1'
expect_line "version=1.1.9"

CURRENT="tags that are no versions are skipped"
run_plan "feat: Add a thing" "" $'v1.1.8\nlatest\nrelease-2\nv2\nv1.1.8.1'
expect_line "version=1.2.0"

CURRENT="no tags at all (fix)"
run_plan "fix: First fix" "" ""
expect_line "version=0.0.1"

CURRENT="no tags at all (feat)"
run_plan "feat: First feature" "" ""
expect_line "version=0.1.0"

CURRENT="the tag list may end without a newline and have blank lines"
run_plan "fix: Stop the crash" "" $'\nv1.1.8\n\n'
expect_line "version=1.1.9"

# The notes: the Summary of the description, without the line that closes the issue; the title when there is none.
CURRENT="the notes hold the Summary"
run_plan "fix: Stop the crash" $'## Summary\n\n- First change.\n- Second change.\n\nCloses #12' "$TAGS"
expect_code 0
expect_notes $'## What changed\n\n- First change.\n- Second change.'

CURRENT="the Summary ends at the next section"
run_plan "fix: Stop the crash" $'## Summary\n\n- Only this.\n\n## Notes\n\nNot this.\n\nCloses #3' "$TAGS"
expect_notes $'## What changed\n\n- Only this.'

CURRENT="the Summary is not the first section"
run_plan "fix: Stop the crash" $'Some words.\n\n## Summary\n\n- The change.\n\nFixes #4' "$TAGS"
expect_notes $'## What changed\n\n- The change.'

CURRENT="a line that closes an issue inside the Summary is left out"
run_plan "fix: Stop the crash" $'## Summary\n\n- The change.\nCloses #5\n- Another.' "$TAGS"
expect_notes $'## What changed\n\n- The change.\n- Another.'

CURRENT="every keyword that closes an issue is left out"
run_plan "fix: Stop the crash" $'## Summary\n\n- The change.\n\nResolves #6\nfixes #7\nCLOSES #8' "$TAGS"
expect_notes $'## What changed\n\n- The change.'

CURRENT="a subheading belongs to the Summary"
run_plan "fix: Stop the crash" $'## Summary\n\n- The change.\n\n### Why\n\nBecause.\n\nCloses #9' "$TAGS"
expect_notes $'## What changed\n\n- The change.\n\n### Why\n\nBecause.'

CURRENT="spaces after the title are not part of the note"
run_plan "fix: Stop the crash on start   " "" "$TAGS"
expect_notes $'## What changed\n\n- Stop the crash on start'

CURRENT="no Summary: the title is the note"
run_plan "fix: Stop the crash on start" $'Closes #7' "$TAGS"
expect_notes $'## What changed\n\n- Stop the crash on start'

CURRENT="an empty Summary: the title is the note"
run_plan "fix: Stop the crash on start" $'## Summary\n\n\nCloses #7' "$TAGS"
expect_notes $'## What changed\n\n- Stop the crash on start'

CURRENT="no description at all: the title is the note"
run_plan "feat: Add the CSV import" "" "$TAGS"
expect_notes $'## What changed\n\n- Add the CSV import'

CURRENT="Windows line ends in the description"
run_plan "fix: Stop the crash" $'## Summary\r\n\r\n- The change.\r\n\r\nCloses #1\r\n' "$TAGS"
expect_notes $'## What changed\n\n- The change.'

CURRENT="the heading may have spaces after it"
run_plan "fix: Stop the crash" $'## Summary  \n\n- The change.' "$TAGS"
expect_notes $'## What changed\n\n- The change.'

# Nothing in a title or a description is ever run.
CURRENT="special characters are text"
run_plan 'fix: handle "quotes", $(touch CANARY1) and `touch CANARY2`' $'## Summary\n\n- Handle $(touch CANARY3) and `touch CANARY4` and "quotes" and \\n and %s.' "$TAGS"
expect_code 0
expect_line "release=true"
expect_notes $'## What changed\n\n- Handle $(touch CANARY3) and `touch CANARY4` and "quotes" and \\n and %s.'
if ls "$WORK"/CANARY* >/dev/null 2>&1; then fail "a command from the title or the description was run"; else pass; fi

# The output has only what GITHUB_OUTPUT may get: key=value lines.
CURRENT="the output has only key=value lines"
run_plan "fix: Stop the crash" "" "$TAGS"
if grep -vqE '^[a-z]+=[^[:space:]]*$' "$WORK/out"; then fail "a line of the output is not key=value: $(cat "$WORK/out")"; else pass; fi

# ── build-pkg.sh (macOS only) ────────────────────────────────────────────────────────────

make_fake_app() {
  local app="$1/Where is My Money.app"
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key><string>io.github.grinserkater.whereismymoney</string>
  <key>CFBundleName</key><string>Where is My Money</string>
  <key>CFBundleShortVersionString</key><string>9.9.9</string>
  <key>CFBundleVersion</key><string>9.9.9</string>
  <key>CFBundleExecutable</key><string>WhereIsMyMoney.Desktop</string>
</dict>
</plist>
PLIST
  printf '#!/bin/sh\nexit 0\n' > "$app/Contents/MacOS/WhereIsMyMoney.Desktop"
  chmod +x "$app/Contents/MacOS/WhereIsMyMoney.Desktop"
  echo "icon" > "$app/Contents/Resources/AppIcon.icns"
  ln -s WhereIsMyMoney.Desktop "$app/Contents/MacOS/link"
  printf '%s' "$app"
}

if [ "$(uname)" = "Darwin" ]; then
  CURRENT="build-pkg: a package with a checksum"
  FAKE="$WORK/fake"; mkdir -p "$FAKE"
  APP="$(make_fake_app "$FAKE")"
  OUT="$WORK/pkg-out"
  "$BUILD_PKG" "$APP" "9.9.9" "$OUT" >"$WORK/bp.out" 2>"$WORK/bp.err"
  BP=$?
  if [ "$BP" -eq 0 ]; then pass; else fail "the exit code is $BP (stderr: $(cat "$WORK/bp.err"))"; fi

  PKG="$OUT/Where-is-My-Money-9.9.9-macos-arm64.pkg"
  SUM="$PKG.sha256"
  if [ -f "$PKG" ] && [ -f "$SUM" ]; then pass; else fail "the package or its checksum is missing (found: $(ls "$OUT" 2>&1 | tr '\n' ' '))"; fi

  CURRENT="build-pkg: the checksum file checks out and names the file without a path"
  if ( cd "$OUT" && shasum -a 256 -c "Where-is-My-Money-9.9.9-macos-arm64.pkg.sha256" >/dev/null 2>&1 ); then pass; else fail "shasum -c failed: $(cat "$SUM" 2>&1)"; fi

  CURRENT="build-pkg: the checksum file holds the bare name of the package"
  if grep -Eq '^[0-9a-f]{64}  Where-is-My-Money-9\.9\.9-macos-arm64\.pkg$' "$SUM"; then pass; else fail "the checksum line is not 'hash  name': $(cat "$SUM" 2>&1)"; fi

  CURRENT="build-pkg: the package installs the app into /Applications, is not relocatable and is named for the app"
  rm -rf "$WORK/exp"; pkgutil --expand "$PKG" "$WORK/exp" >/dev/null 2>&1
  INFO="$(cat "$WORK/exp/PackageInfo" 2>/dev/null)"
  case "$INFO" in *'install-location="/Applications"'*) pass ;; *) fail "install-location is not /Applications" ;; esac
  case "$INFO" in *'<relocate/>'*) pass ;; *) fail "the package is relocatable (the installer would update a copy of the app wherever it finds it)" ;; esac
  case "$INFO" in *'identifier="io.github.grinserkater.whereismymoney.pkg"'*) pass ;; *) fail "the identifier is wrong" ;; esac
  case "$INFO" in *'version="9.9.9"'*) pass ;; *) fail "the version is wrong" ;; esac
  case "$INFO" in *'<bundle-version>'*) fail "the package checks the version of the installed app, so it would not replace a newer or equal one" ;; *) pass ;; esac

  CURRENT="build-pkg: the payload is the app as it was (permissions and links too)"
  rm -rf "$WORK/exp-full"; pkgutil --expand-full "$PKG" "$WORK/exp-full" >/dev/null 2>&1
  if diff -rq "$APP" "$WORK/exp-full/Payload/Where is My Money.app" >/dev/null 2>&1; then pass; else fail "the payload differs from the app: $(diff -rq "$APP" "$WORK/exp-full/Payload/Where is My Money.app" 2>&1 | head -3)"; fi
  if [ -x "$WORK/exp-full/Payload/Where is My Money.app/Contents/MacOS/WhereIsMyMoney.Desktop" ]; then pass; else fail "the executable lost its permissions"; fi
  if [ -L "$WORK/exp-full/Payload/Where is My Money.app/Contents/MacOS/link" ]; then pass; else fail "the link was turned into a file"; fi

  CURRENT="build-pkg: the app is not touched"
  if [ -f "$APP/Contents/Info.plist" ] && [ ! -e "$APP/../components.plist" ]; then pass; else fail "the app or its folder was changed"; fi

  CURRENT="build-pkg: a second run replaces the files"
  "$BUILD_PKG" "$APP" "9.9.9" "$OUT" >/dev/null 2>&1; BP2=$?
  if [ "$BP2" -eq 0 ]; then pass; else fail "the second run failed with $BP2"; fi

  CURRENT="build-pkg: no app"
  "$BUILD_PKG" "$FAKE/Missing.app" "9.9.9" "$WORK/o2" >/dev/null 2>"$WORK/bp.err"; BP=$?
  if [ "$BP" -eq 1 ]; then pass; else fail "the exit code is $BP, not 1"; fi
  if grep -Fq "Missing.app' does not exist" "$WORK/bp.err"; then pass; else fail "the error does not say which app does not exist: $(cat "$WORK/bp.err")"; fi

  for bad in "1.2" "v1.2.3" "1.2.3-rc.1" "" "a.b.c"; do
    CURRENT="build-pkg: the version '$bad' is refused"
    "$BUILD_PKG" "$APP" "$bad" "$WORK/o3" >/dev/null 2>"$WORK/bp.err"; BP=$?
    if [ "$BP" -eq 1 ]; then pass; else fail "the exit code is $BP, not 1"; fi
  done

  CURRENT="build-pkg: too few arguments"
  "$BUILD_PKG" >/dev/null 2>&1; BP=$?
  if [ "$BP" -eq 1 ]; then pass; else fail "the exit code is $BP, not 1"; fi
  "$BUILD_PKG" "$APP" "9.9.9" >/dev/null 2>&1; BP=$?
  if [ "$BP" -eq 1 ]; then pass; else fail "two arguments: the exit code is $BP, not 1"; fi

  CURRENT="build-pkg: too many arguments"
  "$BUILD_PKG" "$APP" "9.9.9" "$WORK/o4" "more" >/dev/null 2>&1; BP=$?
  if [ "$BP" -eq 1 ]; then pass; else fail "the exit code is $BP, not 1"; fi
  if [ ! -e "$WORK/o4" ]; then pass; else fail "a package was made although the arguments were wrong"; fi
else
  echo "skipped: the tests of build-pkg.sh need macOS"
fi

# ── the workflow (.github/workflows/release.yml): its structure, not its run (that needs GitHub) ─────────────────────

WORKFLOW="$HERE/../../.github/workflows/release.yml"
FACTS="$WORK/workflow-facts"

if command -v ruby >/dev/null 2>&1; then
  CURRENT="workflow: it can be read"
  cat > "$WORK/facts.rb" <<'RUBY'
require 'yaml'
wf = YAML.load_file(ARGV[0])
on = wf['on'] || wf[true]
perms = ->(h) { (h || {}).map { |k, v| "#{k}:#{v}" }.sort.join(',') }
puts "trigger.pull_request.types=#{on['pull_request']['types'].join(',')}"
puts "trigger.pull_request.branches=#{on['pull_request']['branches'].join(',')}"
puts "trigger.dispatch.inputs=#{on['workflow_dispatch']['inputs'].keys.sort.join(',')}"
puts "trigger.dispatch.dry_run_default=#{on['workflow_dispatch']['inputs']['dry_run']['default']}"
puts "permissions=#{perms.call(wf['permissions'])}"
puts "shell=#{wf.dig('defaults', 'run', 'shell')}"
puts "concurrency.group=#{wf['concurrency']['group']}"
puts "concurrency.cancel=#{wf['concurrency']['cancel-in-progress']}"
puts "jobs=#{wf['jobs'].keys.join(',')}"
wf['jobs'].each do |name, job|
  puts "#{name}.runs-on=#{job['runs-on']}"
  puts "#{name}.needs=#{Array(job['needs']).join(',')}"
  puts "#{name}.permissions=#{perms.call(job['permissions'])}"
  puts "#{name}.if=#{job['if']}"
  puts "#{name}.timeout=#{job['timeout-minutes']}"
  puts "#{name}.app=#{(job['env'] || {})['APP']}" if (job['env'] || {})['APP']
  (job['steps'] || []).each do |step|
    puts "#{name}.uses=#{step['uses']}" if step['uses']
    run = step['run'].to_s
    puts "#{name}.run-has-expression" if run.include?('${{')
    puts "#{name}.run-pushes" if run =~ /git push/
    puts "#{name}.run-tags-locally" if run =~ /git tag "\$TAG"/
    puts "#{name}.run-creates-release-at-the-commit" if run.include?('gh release create') && run.include?('--target "$SHA"')
    puts "#{name}.run-reads-the-title-from-a-file" if run.include?('$(cat "$RUNNER_TEMP/pr-title")')
    puts "#{name}.upload-if=#{step['if']}" if step['uses'].to_s.start_with?('actions/upload-artifact')
    puts "#{name}.checkout=#{(step['with'] || {})['path']}:#{(step['with'] || {})['ref']}" if step['uses'].to_s.start_with?('actions/checkout')
    puts "#{name}.fetch-depth=#{(step['with'] || {})['path']}:#{(step['with'] || {})['fetch-depth']}" if step['uses'].to_s.start_with?('actions/checkout')
    dir = step['working-directory']
    puts "#{name}.plans-in=#{dir}" if run.include?('plan-release.sh')
    puts "#{name}.plan-script=#{run[/\S*plan-release\.sh/]}" if run.include?('plan-release.sh')
    puts "#{name}.tests-scripts-with=#{run.strip}" if run.include?('run-tests.sh')
    puts "#{name}.tests-app-in=#{dir}" if run.include?('dotnet test')
    puts "#{name}.tags-in=#{dir}" if run =~ /git tag "\$TAG"/
    puts "#{name}.publishes-in=#{dir}" if run.include?('dotnet publish')
    puts "#{name}.packs-with=#{run.strip}" if run.include?('build-pkg.sh')
    puts "#{name}.release-if=#{step['if']}" if run.include?('gh release create')
  end
end
RUBY
  if [ -f "$WORKFLOW" ] && ruby "$WORK/facts.rb" "$WORKFLOW" > "$FACTS" 2>"$WORK/facts.err"; then pass; else fail "the workflow is missing or no YAML: $(cat "$WORK/facts.err" 2>&1)"; : > "$FACTS"; fi

  expect_fact() {
    if grep -Fxq -- "$1" "$FACTS"; then pass; else fail "the workflow has no '$1' (it has: $(grep -F -- "${1%%=*}" "$FACTS" | tr '\n' '|'))"; fi
  }
  expect_no_fact() {
    if grep -Eq -- "$1" "$FACTS"; then fail "the workflow has '$(grep -E -- "$1" "$FACTS" | head -1)'"; else pass; fi
  }

  CURRENT="workflow: it starts when a pull request into master is closed, or by hand"
  expect_fact "trigger.pull_request.types=closed"
  expect_fact "trigger.pull_request.branches=master"
  expect_fact "trigger.dispatch.inputs=dry_run,pr"
  expect_fact "trigger.dispatch.dry_run_default=true"

  CURRENT="workflow: it can only read, except the job that releases; runs one at a time and none is cancelled"
  expect_fact "permissions=contents:read"
  expect_fact "release.permissions=contents:write"
  expect_fact "plan.permissions=contents:read,pull-requests:read"
  expect_fact "test.permissions="
  expect_fact "concurrency.group=release"
  expect_fact "concurrency.cancel=false"
  expect_fact "shell=bash"

  CURRENT="workflow: three jobs in order, the one that packages runs on macOS, and none can run for ever"
  expect_fact "jobs=plan,test,release"
  expect_fact "plan.runs-on=ubuntu-24.04"
  expect_fact "test.runs-on=ubuntu-24.04"
  expect_fact "release.runs-on=macos-15"
  expect_fact "plan.needs="
  expect_fact "test.needs=plan"
  expect_fact "release.needs=plan,test"
  expect_fact "plan.timeout=10"
  expect_fact "test.timeout=20"
  expect_fact "release.timeout=30"

  CURRENT="workflow: only a merged pull request, and only when the plan says there is a release"
  expect_fact "plan.if=github.event_name == 'workflow_dispatch' || github.event.pull_request.merged == true"
  expect_fact "test.if=needs.plan.outputs.release == 'true'"
  expect_fact "release.if=needs.plan.outputs.release == 'true'"

  CURRENT="workflow: no text of a pull request or output of a job is put into a script"
  expect_no_fact '\.run-has-expression$'
  expect_fact "plan.run-reads-the-title-from-a-file"

  CURRENT="workflow: the tag is made with the release, at the commit of the merge, and never pushed"
  expect_fact "release.run-creates-release-at-the-commit"
  expect_no_fact '\.run-pushes$'
  expect_fact "release.run-tags-locally"

  CURRENT="workflow: a dry run makes no release and keeps the package"
  expect_fact "release.release-if=inputs.dry_run != true"
  expect_fact "release.upload-if=inputs.dry_run == true"

  CURRENT="workflow: the scripts come from the default branch, the app from the merge commit (a pull request merged before the scripts existed can be released too)"
  expect_fact "plan.checkout=tools:\${{ github.event.repository.default_branch }}"
  expect_fact "test.checkout=tools:\${{ github.event.repository.default_branch }}"
  expect_fact "test.checkout=source:\${{ needs.plan.outputs.sha }}"
  expect_fact "release.checkout=tools:\${{ github.event.repository.default_branch }}"
  expect_fact "release.checkout=source:\${{ needs.plan.outputs.sha }}"
  expect_no_fact '\.checkout=:'
  expect_no_fact '^plan\.checkout=source'
  expect_fact "plan.fetch-depth=tools:0"
  expect_fact "test.fetch-depth=tools:0"
  expect_fact "test.fetch-depth=source:0"
  expect_fact "release.fetch-depth=tools:0"
  expect_fact "release.fetch-depth=source:0"
  expect_no_fact 'fetch-depth=[a-z]*:([^0]|$)'
  expect_fact "release.app=source/src/WhereIsMyMoney.Desktop/bin/Release/net10.0/osx-arm64/Where is My Money.app"
  expect_fact "plan.plans-in=tools"
  expect_fact "plan.plan-script=.github/scripts/plan-release.sh"
  expect_fact "test.tests-scripts-with=tools/tests/release-scripts/run-tests.sh"
  expect_fact "test.tests-app-in=source"
  expect_fact "release.tags-in=source"
  expect_fact "release.publishes-in=source"
  expect_fact 'release.packs-with=tools/.github/scripts/build-pkg.sh "$APP" "$VERSION" "$RUNNER_TEMP/release"'

  CURRENT="workflow: only the official actions, each pinned to a major version"
  USES="$(grep -E '\.uses=' "$FACTS" || true)"
  if [ -n "$USES" ]; then pass; else fail "no action is used"; fi
  for pinned in 'actions/checkout@v7' 'actions/setup-dotnet@v6' 'actions/upload-artifact@v7'; do
    action="${pinned%@*}"
    if grep -Fq -- "uses=$pinned" "$FACTS"; then pass; else fail "the workflow does not use $pinned (the older ones run on Node.js 20, which GitHub is retiring)"; fi
    OLD="$(grep -F -- "uses=$action@" "$FACTS" | grep -v -- "uses=$pinned\$" || true)"
    if [ -z "$OLD" ]; then pass; else fail "a step still uses an older version of $action: $(printf '%s' "$OLD" | head -1)"; fi
  done
  if printf '%s\n' "$USES" | grep -vqE '^[a-z]+\.uses=actions/(checkout|setup-dotnet|upload-artifact)@v[0-9]+$'; then
    fail "an action is not an official one at a major version: $(printf '%s\n' "$USES" | grep -vE '^[a-z]+\.uses=actions/(checkout|setup-dotnet|upload-artifact)@v[0-9]+$' | head -2 | tr '\n' '|')"
  else pass; fi
  # ── the workflow of the checks (.github/workflows/ci.yml) ──────────────────────────────────────────────────────────
  CI_WORKFLOW="$HERE/../../.github/workflows/ci.yml"
  FACTS="$WORK/ci-facts"

  CURRENT="ci: it can be read"
  cat > "$WORK/ci-facts.rb" <<'RUBY'
require 'yaml'
text = File.read(ARGV[0])
wf = YAML.load(text)
on = wf['on'] || wf[true]
perms = ->(h) { (h || {}).map { |k, v| "#{k}:#{v}" }.sort.join(',') }
puts "name=#{wf['name']}"
puts "triggers=#{on.keys.sort.join(',')}"
puts "trigger.pull_request.branches=#{Array(on['pull_request'] && on['pull_request']['branches']).join(',')}"
puts "permissions=#{perms.call(wf['permissions'])}"
puts "writes" if text =~ /:\s*write\b/
puts "uses-secrets" if text.include?('secrets.')
puts "concurrency.group=#{wf['concurrency'] && wf['concurrency']['group']}"
puts "concurrency.cancel=#{wf['concurrency'] && wf['concurrency']['cancel-in-progress']}"
puts "shell=#{wf.dig('defaults', 'run', 'shell')}"
puts "jobs=#{wf['jobs'].keys.join(',')}"
wf['jobs'].each do |name, job|
  puts "#{name}.runs-on=#{job['runs-on']}"
  puts "#{name}.permissions=#{perms.call(job['permissions'])}"
  puts "#{name}.timeout=#{job['timeout-minutes']}"
  order = []
  (job['steps'] || []).each do |step|
    with = step['with'] || {}
    uses = step['uses'].to_s
    run = step['run'].to_s
    puts "#{name}.uses=#{uses}" unless uses.empty?
    puts "#{name}.run-has-expression" if run.include?('${{')
    if uses.start_with?('actions/checkout')
      order << 'checkout'
      puts "#{name}.checkout-fetch-depth=#{with['fetch-depth']}"
    end
    if uses.start_with?('actions/setup-dotnet')
      order << 'setup-dotnet'
      puts "#{name}.dotnet-version=#{with['dotnet-version']}"
    end
    if run.include?('dotnet build')
      order << 'build'
      puts "#{name}.builds-with=#{run.strip}"
    end
    if run.include?('dotnet test')
      order << 'test'
      puts "#{name}.tests-with=#{run.strip}"
    end
    if run.include?('run-tests.sh')
      order << 'scripts'
      puts "#{name}.tests-scripts-with=#{run.strip}"
    end
  end
  puts "#{name}.order=#{order.join(',')}"
end
RUBY
  if [ -f "$CI_WORKFLOW" ] && ruby "$WORK/ci-facts.rb" "$CI_WORKFLOW" > "$FACTS" 2>"$WORK/facts.err"; then pass; else fail "the workflow is missing or no YAML: $(cat "$WORK/facts.err" 2>&1)"; : > "$FACTS"; fi

  CURRENT="ci: it starts on a pull request into master, and on nothing else"
  expect_fact "name=CI"
  expect_fact "triggers=pull_request"
  expect_fact "trigger.pull_request.branches=master"

  CURRENT="ci: it can only read, uses no secret, and puts no text of a pull request into a script"
  expect_fact "permissions=contents:read"
  expect_fact "build-and-test.permissions="
  expect_no_fact '^writes$'
  expect_no_fact '^uses-secrets$'
  expect_no_fact '\.run-has-expression$'

  CURRENT="ci: two jobs on Linux that cannot run for ever, and a newer push to a pull request cancels the older run"
  expect_fact "jobs=build-and-test,android-build"
  expect_fact "build-and-test.runs-on=ubuntu-24.04"
  expect_fact "build-and-test.timeout=20"
  expect_fact 'concurrency.group=ci-${{ github.ref }}'
  expect_fact "concurrency.cancel=true"
  expect_fact "shell=bash"

  CURRENT="ci: the whole history is fetched (MinVer needs the tags), then .NET 10, the build, the tests of the app and of the scripts, in this order"
  expect_fact "build-and-test.checkout-fetch-depth=0"
  expect_fact "build-and-test.dotnet-version=10.0.x"
  expect_fact "build-and-test.order=checkout,setup-dotnet,build,test,scripts"

  CURRENT="ci: the Android job only reads, fetches the whole history, installs .NET 10, and builds the Android solution (Debug) with no warning"
  expect_fact "android-build.runs-on=ubuntu-24.04"
  expect_fact "android-build.timeout=30"
  expect_fact "android-build.permissions="
  expect_fact "android-build.checkout-fetch-depth=0"
  expect_fact "android-build.dotnet-version=10.0.x"
  expect_fact "android-build.order=checkout,setup-dotnet,build"
  expect_fact "android-build.builds-with=dotnet build WhereIsMyMoney.Android.slnx -c Debug -warnaserror -warnnotaserror:NU1901,NU1902,NU1903,NU1904"

  CURRENT="ci: a warning fails the build (but not the warnings of NuGet about vulnerabilities), and the tests run on what was built"
  expect_fact "build-and-test.builds-with=dotnet build WhereIsMyMoney.slnx -c Release -warnaserror -warnnotaserror:NU1901,NU1902,NU1903,NU1904"
  expect_fact "build-and-test.tests-with=dotnet test WhereIsMyMoney.slnx --nologo -c Release --no-build"
  expect_fact "build-and-test.tests-scripts-with=tests/release-scripts/run-tests.sh"

  CURRENT="ci: only the official actions, each pinned to a major version"
  CI_USES="$(grep -E '\.uses=' "$FACTS" || true)"
  for pinned in 'actions/checkout@v7' 'actions/setup-dotnet@v6'; do
    if grep -Fxq -- "build-and-test.uses=$pinned" "$FACTS"; then pass; else fail "the workflow does not use $pinned"; fi
  done
  if printf '%s\n' "$CI_USES" | grep -vqE '^[a-z-]+\.uses=actions/(checkout@v7|setup-dotnet@v6)$'; then
    fail "an action is not one of the two official ones at the expected major version: $(printf '%s\n' "$CI_USES" | grep -vE '^[a-z-]+\.uses=actions/(checkout@v7|setup-dotnet@v6)$' | head -2 | tr '\n' '|')"
  else pass; fi
else
  echo "skipped: the tests of the workflow need ruby"
fi

# ── publish-public.sh ────────────────────────────────────────────────────────────────────
# The private repository is a bare "origin" whose name ends with -dev (as the real one will), the public one is an empty bare repository
# with the same name without -dev. gh is replaced by a script that keeps the releases in folders; nothing here touches the network.

PUBLISH="$SCRIPTS/publish-public.sh"
PUB="$WORK/pub"
FAKE_GH="$PUB/gh-store"
PUB_SOURCE=""
PUB_TARGET=""
PRIVATE="$PUB/o/app-dev.git"
PUBLIC="$PUB/o/app.git"

# pub_commit MESSAGE AUTHOR-NAME AUTHOR-EMAIL COMMITTER-NAME COMMITTER-EMAIL: commits what is staged in the working copy of the private repository
pub_commit() {
  GIT_AUTHOR_NAME="$2" GIT_AUTHOR_EMAIL="$3" GIT_COMMITTER_NAME="$4" GIT_COMMITTER_EMAIL="$5" \
    git -C "$PUB/work" commit -q --allow-empty -m "$1"
}

pub_file() { # PATH CONTENT
  mkdir -p "$(dirname "$PUB/work/$1")"
  printf '%s\n' "$2" > "$PUB/work/$1"
  git -C "$PUB/work" add -- "$1"
}

# pub_release VERSION: a release of the private repository, with the package, its checksum and the notes
pub_release() {
  local dir="$FAKE_GH/releases/o__app-dev/v$1" name="Where-is-My-Money-$1-macos-arm64.pkg"
  mkdir -p "$dir/assets"
  printf 'package %s\n' "$1" > "$dir/assets/$name"
  (cd "$dir/assets" && shasum -a 256 "$name" > "$name.sha256")
  printf '## What changed\n\n- Version %s.\n' "$1" > "$dir/notes.md"
  printf 'Where is My Money %s\n' "$1" > "$dir/title.txt"
}

pub_setup() {
  rm -rf "$PUB"
  mkdir -p "$PUB/o" "$PUB/bin" "$FAKE_GH"
  PUB_SOURCE=""
  PUB_TARGET=""
  git init -q --bare -b master "$PRIVATE"
  git init -q --bare -b master "$PUBLIC"
  git init -q -b master "$PUB/work"
  git -C "$PUB/work" remote add origin "$PRIVATE"
  cat > "$PUB/bin/gh" <<'FAKE'
#!/usr/bin/env bash
# A stand-in for gh: a release is a folder $FAKE_GH/releases/<owner>__<repo>/<tag>; every call is written to $FAKE_GH/calls.log
echo "$*" >> "$FAKE_GH/calls.log"
[ "${1:-}" = release ] || { echo "fake gh: unexpected: $*" >&2; exit 2; }
action="$2"; tag="$3"; shift 3
repo=""; json=""; dir=""; title=""; notes=""; files=()
while [ $# -gt 0 ]; do
  case "$1" in
    --repo) repo="$2"; shift 2 ;;
    --json) json="$2"; shift 2 ;;
    --jq) shift 2 ;;
    --dir) dir="$2"; shift 2 ;;
    --title) title="$2"; shift 2 ;;
    --notes-file) notes="$2"; shift 2 ;;
    --latest|--verify-tag) shift ;;
    -*) echo "fake gh: unexpected flag $1" >&2; exit 2 ;;
    *) files+=("$1"); shift ;;
  esac
done
release="$FAKE_GH/releases/${repo//\//__}/$tag"
case "$action" in
  view)
    [ -d "$release" ] || { echo "release not found" >&2; exit 1; }
    case "$json" in
      "") ;;
      body) cat "$release/notes.md" ;;
      name) cat "$release/title.txt" ;;
      *) echo "fake gh: unexpected json $json" >&2; exit 2 ;;
    esac ;;
  download)
    [ -d "$release" ] || { echo "release not found" >&2; exit 1; }
    mkdir -p "$dir"; cp "$release/assets/"* "$dir/" ;;
  create)
    mkdir -p "$release/assets"; cp "${files[@]}" "$release/assets/"; cp "$notes" "$release/notes.md"; printf '%s\n' "$title" > "$release/title.txt" ;;
  *) echo "fake gh: unexpected action $action" >&2; exit 2 ;;
esac
FAKE
  chmod +x "$PUB/bin/gh"
  : > "$FAKE_GH/calls.log"

  # 1: the rules of work, the icon and the code, by a developer with a private address, committed by GitHub
  pub_file CLAUDE.md "rules one"
  pub_file src/App/code.txt "one"
  pub_file src/App/Assets/avalonia-logo.ico "icon"
  pub_commit First Dev dev@private.example GitHub noreply@github.com
  # an annotated tag (its tagger is the owner), the others are lightweight
  GIT_COMMITTER_NAME=Owner GIT_COMMITTER_EMAIL=sergos@sergos.ch git -C "$PUB/work" tag -a v1.0.0 -m "Version 1.0.0"
  # 2: only the rules (nothing is left of this commit once they are removed)
  pub_file CLAUDE.md "rules two"
  pub_commit "Only the rules" Dev dev@private.example Dev dev@private.example
  # 3
  pub_file src/App/code.txt "two"
  pub_file src/App/Assets/other.txt "other"
  pub_commit Second Dev dev@private.example GitHub noreply@github.com
  git -C "$PUB/work" tag v1.1.0
  # 4: by the owner, with another address
  pub_file src/App/code.txt "three"
  pub_commit Third Owner old@mail.example Owner old@mail.example
  git -C "$PUB/work" push -q origin master --tags
  # another branch of the private repository, with a commit and a tag of its own: they must not be published
  git -C "$PUB/work" checkout -q -b other
  pub_file secret.txt "secret"
  pub_commit "Other branch" Dev dev@private.example Dev dev@private.example
  git -C "$PUB/work" tag v0.9.0
  git -C "$PUB/work" push -q origin other v0.9.0
  git -C "$PUB/work" checkout -q master
  pub_release 1.0.0
  pub_release 1.1.0
}

# pub_add_version VERSION: two more commits and a tag with a release in the private repository
pub_add_version() {
  pub_file src/App/code.txt "code $1"
  pub_commit "Change $1" Dev dev@private.example GitHub noreply@github.com
  pub_file src/App/more.txt "more $1"
  pub_commit "Add $1" Dev dev@private.example GitHub noreply@github.com
  git -C "$PUB/work" tag "v$1"
  git -C "$PUB/work" push -q origin master --tags
  pub_release "$1"
}

# pub_run ARGS: the result is in $CODE, $WORK/out and $WORK/err
pub_run() {
  ( cd "$WORK" && env PATH="$PUB/bin:$PATH" FAKE_GH="$FAKE_GH" \
      PUBLISH_SOURCE_URL="${PUB_SOURCE:-$PRIVATE}" ${PUB_TARGET:+"PUBLISH_TARGET_URL=$PUB_TARGET"} \
      "$PUBLISH" "$@" ) >"$WORK/out" 2>"$WORK/err"
  CODE=$?
}

pub_eq() { # EXPECTED ACTUAL WHAT
  if [ "$1" = "$2" ]; then pass; else fail "$3: expected '$1', got '$2'"; fi
}

pub_out_has() {
  if grep -Fq -- "$1" "$WORK/out"; then pass; else fail "the output has no '$1' (the output was: $(tr '\n' '|' < "$WORK/out"))"; fi
}

pub_target_is_empty() {
  pub_eq "" "$(git -C "$PUBLIC" for-each-ref)" "the public repository has references: $1"
}

pub_no_release_created() {
  if grep -q '^release create' "$FAKE_GH/calls.log"; then fail "a release was created: $(grep '^release create' "$FAKE_GH/calls.log")"; else pass; fi
}

pub_hashes() { git -C "$1" for-each-ref --format='%(refname) %(objectname)'; }

if command -v git >/dev/null 2>&1; then
  CURRENT="publish-public.sh: the first publication rewrites the addresses and removes the two files"
  pub_setup
  BEFORE="$(pub_hashes "$PRIVATE")"
  pub_run v1.1.0
  expect_code 0
  pub_eq 4 "$(git -C "$PUBLIC" rev-list --count master)" "the number of the commits (an empty one stays)"
  pub_eq "sergos@sergos.ch sergos@sergos.ch" "$(git -C "$PUBLIC" log master --format='%ae %ce' | sort -u)" "the addresses"
  pub_eq "Dev Owner" "$(git -C "$PUBLIC" log master --format='%an' | sort -u | tr '\n' ' ' | sed 's/ $//')" "the names of the authors"
  pub_eq "Dev GitHub Owner" "$(git -C "$PUBLIC" log master --format='%cn' | sort -u | tr '\n' ' ' | sed 's/ $//')" "the names of the committers"
  pub_eq "Third|Second|Only the rules|First" "$(git -C "$PUBLIC" log master --format='%s' | tr '\n' '|' | sed 's/|$//')" "the messages"
  pub_eq 0 "$(git -C "$PUBLIC" log --all --format= --name-only | grep -c 'CLAUDE.md')" "CLAUDE.md in the history"
  pub_eq 0 "$(git -C "$PUBLIC" log --all --format= --name-only | grep -c 'avalonia-logo.ico')" "the icon in the history"
  pub_eq 0 "$(git -C "$PUBLIC" rev-list --objects --all | grep -c -E 'CLAUDE|avalonia-logo')" "the two files among the objects"
  pub_eq 0 "$(git -C "$PUBLIC" rev-list --objects --all | grep -c 'secret')" "the other branch of the private repository"
  pub_eq "three" "$(git -C "$PUBLIC" show master:src/App/code.txt)" "the code"
  pub_eq "other" "$(git -C "$PUBLIC" show master:src/App/Assets/other.txt)" "the other file of the same folder"
  pub_eq "v1.0.0 v1.1.0" "$(git -C "$PUBLIC" tag | sort | tr '\n' ' ' | sed 's/ $//')" "the tags"
  pub_eq "First" "$(git -C "$PUBLIC" log -1 --format=%s v1.0.0)" "the commit of v1.0.0"
  pub_eq "Second" "$(git -C "$PUBLIC" log -1 --format=%s v1.1.0)" "the commit of v1.1.0"
  pub_eq "$BEFORE" "$(pub_hashes "$PRIVATE")" "the private repository"
  pub_eq 2 "$(git -C "$PRIVATE" rev-list --objects --all | grep -c 'CLAUDE.md')" "the two versions of CLAUDE.md in the private repository"
  pub_eq "dev@private.example noreply@github.com old@mail.example" "$(git -C "$PRIVATE" log master --format='%ae %ce' | tr ' ' '\n' | sort -u | tr '\n' ' ' | sed 's/ $//')" "the addresses of the private repository"
  pub_out_has "new commits on master: 4"
  pub_out_has "new tags: v1.0.0 v1.1.0"

  CURRENT="publish-public.sh: the release of the tag is copied, the others are not"
  pub_eq 1 "$(grep -c '^release create' "$FAKE_GH/calls.log")" "the number of the releases that were created"
  RELEASE="$FAKE_GH/releases/o__app/v1.1.0"
  NAME="Where-is-My-Money-1.1.0-macos-arm64.pkg"
  pub_eq "$(cat "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/$NAME")" "$(cat "$RELEASE/assets/$NAME" 2>/dev/null)" "the package"
  pub_eq "$(cat "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/$NAME.sha256")" "$(cat "$RELEASE/assets/$NAME.sha256" 2>/dev/null)" "the checksum"
  pub_eq "$(cat "$FAKE_GH/releases/o__app-dev/v1.1.0/notes.md")" "$(cat "$RELEASE/notes.md" 2>/dev/null)" "the notes"
  pub_eq "Where is My Money 1.1.0" "$(cat "$RELEASE/title.txt" 2>/dev/null)" "the title"
  if [ ! -e "$FAKE_GH/releases/o__app/v1.0.0" ]; then pass; else fail "the release of the older version was copied too"; fi
  CREATE="$(grep '^release create' "$FAKE_GH/calls.log")"
  case "$CREATE" in *"--verify-tag"*) pass ;; *) fail "the release is not made with --verify-tag: $CREATE" ;; esac
  case "$CREATE" in *"--latest"*) pass ;; *) fail "the release is not made with --latest: $CREATE" ;; esac
  case "$CREATE" in *"--repo o/app "*) pass ;; *) fail "the release is not made in the public repository: $CREATE" ;; esac

  CURRENT="publish-public.sh: a second publication adds only the new commits"
  pub_setup
  pub_run v1.1.0
  OLD_COMMITS="$(git -C "$PUBLIC" rev-list --reverse master)"
  OLD_TAGS="$(git -C "$PUBLIC" for-each-ref refs/tags --format='%(refname) %(objectname)')"
  pub_add_version 1.2.0
  pub_run v1.2.0
  expect_code 0
  pub_eq 6 "$(git -C "$PUBLIC" rev-list --count master)" "the number of the commits"
  pub_eq "$OLD_COMMITS" "$(git -C "$PUBLIC" rev-list --reverse master | head -4)" "the old commits"
  pub_eq "$OLD_TAGS" "$(git -C "$PUBLIC" for-each-ref refs/tags --format='%(refname) %(objectname)' | grep -v 'v1.2.0')" "the old tags"
  pub_eq "Add 1.2.0" "$(git -C "$PUBLIC" log -1 --format=%s v1.2.0)" "the commit of v1.2.0"
  pub_eq "sergos@sergos.ch sergos@sergos.ch" "$(git -C "$PUBLIC" log master --format='%ae %ce' | sort -u)" "the addresses"
  pub_out_has "new commits on master: 2"
  pub_out_has "new tags: v1.2.0"
  if [ -d "$FAKE_GH/releases/o__app/v1.2.0" ]; then pass; else fail "the release v1.2.0 was not copied"; fi

  CURRENT="publish-public.sh: a publication with nothing new changes nothing"
  HASHES="$(pub_hashes "$PUBLIC")"
  : > "$FAKE_GH/calls.log"
  pub_run v1.2.0
  expect_code 0
  pub_eq "$HASHES" "$(pub_hashes "$PUBLIC")" "the public repository"
  pub_out_has "new commits on master: 0"
  pub_out_has "new tags: none"
  pub_out_has "already"
  pub_no_release_created

  CURRENT="publish-public.sh: the history of the public repository is never forced"
  pub_setup
  pub_run v1.1.0
  git clone -q "$PUBLIC" "$PUB/foreign" 2>/dev/null
  GIT_AUTHOR_NAME=X GIT_AUTHOR_EMAIL=x@x.example GIT_COMMITTER_NAME=X GIT_COMMITTER_EMAIL=x@x.example git -C "$PUB/foreign" commit -q --allow-empty -m "Foreign"
  git -C "$PUB/foreign" push -q origin master
  FOREIGN="$(git -C "$PUBLIC" rev-parse master)"
  pub_add_version 1.2.0
  pub_run v1.2.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "force"
  pub_eq "$FOREIGN" "$(git -C "$PUBLIC" rev-parse master)" "master of the public repository"
  if ! git -C "$PUBLIC" rev-parse -q --verify refs/tags/v1.2.0 >/dev/null; then pass; else fail "the tag v1.2.0 was pushed"; fi
  if [ ! -e "$FAKE_GH/releases/o__app/v1.2.0" ]; then pass; else fail "the release v1.2.0 was copied"; fi

  CURRENT="publish-public.sh: a tag of the public repository that points elsewhere is not moved, and then nothing is pushed"
  pub_setup
  git clone -q "$PUBLIC" "$PUB/foreign" 2>/dev/null
  GIT_AUTHOR_NAME=X GIT_AUTHOR_EMAIL=x@x.example GIT_COMMITTER_NAME=X GIT_COMMITTER_EMAIL=x@x.example git -C "$PUB/foreign" commit -q --allow-empty -m "Foreign"
  git -C "$PUB/foreign" push -q origin HEAD:refs/tags/v1.0.0
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  pub_eq "refs/tags/v1.0.0 $(git -C "$PUB/foreign" rev-parse HEAD)" "$(pub_hashes "$PUBLIC")" "the public repository (only the foreign tag may be there)"
  pub_no_release_created

  CURRENT="publish-public.sh: --dry-run changes nothing and says what it would do"
  pub_setup
  BEFORE="$(pub_hashes "$PRIVATE")"
  pub_run v1.1.0 --dry-run
  expect_code 0
  pub_target_is_empty "after the dry run"
  pub_no_release_created
  pub_eq "$BEFORE" "$(pub_hashes "$PRIVATE")" "the private repository"
  pub_out_has "new commits on master: 4"
  pub_out_has "new tags: v1.0.0 v1.1.0"
  pub_out_has "dry run"
  pub_out_has "would be copied"
  pub_run --dry-run v1.1.0
  expect_code 0
  pub_target_is_empty "after the dry run with the option first"

  CURRENT="publish-public.sh: a package that does not match its checksum stops everything"
  pub_setup
  printf 'more\n' >> "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/Where-is-My-Money-1.1.0-macos-arm64.pkg"
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "checksum"
  pub_target_is_empty "after the bad checksum"
  pub_no_release_created
  pub_run v1.1.0 --dry-run
  if [ "$CODE" -ne 0 ]; then pass; else fail "the dry run does not check the checksum"; fi

  CURRENT="publish-public.sh: a release without its checksum file stops everything"
  pub_setup
  rm -f "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/"*.sha256
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "checksum"
  pub_target_is_empty "after the release without the checksum file"
  pub_setup
  printf 'x\n' > "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/second.pkg"
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "two packages: the exit code is 0"; fi
  pub_target_is_empty "after the release with two packages"
  pub_setup
  rm -f "$FAKE_GH/releases/o__app-dev/v1.1.0/assets/"*.pkg
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "no package: the exit code is 0"; fi
  pub_target_is_empty "after the release without the package"

  CURRENT="publish-public.sh: a tag without a release stops everything"
  pub_setup
  rm -rf "$FAKE_GH/releases/o__app-dev/v1.1.0"
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "v1.1.0"
  pub_target_is_empty "after the missing release"

  CURRENT="publish-public.sh: the arguments are checked"
  pub_setup
  pub_run
  if [ "$CODE" -ne 0 ]; then pass; else fail "no tag: the exit code is 0"; fi
  expect_error_mentions "usage"
  pub_run 1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "a tag without v: the exit code is 0"; fi
  pub_run v1.1
  if [ "$CODE" -ne 0 ]; then pass; else fail "a tag without the patch number: the exit code is 0"; fi
  pub_run v1.1.0-rc.1
  if [ "$CODE" -ne 0 ]; then pass; else fail "a pre-release tag: the exit code is 0"; fi
  expect_error_mentions "is not vX.Y.Z"
  pub_run --bogus v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "an unknown option: the exit code is 0"; fi
  expect_error_mentions "usage"
  pub_run v1.0.0 v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "two tags: the exit code is 0"; fi
  pub_run v9.9.9
  if [ "$CODE" -ne 0 ]; then pass; else fail "a tag that does not exist: the exit code is 0"; fi
  expect_error_mentions "v9.9.9 is not in master"
  pub_target_is_empty "after the wrong arguments"

  CURRENT="publish-public.sh: the private and the public repository must not be the same"
  pub_setup
  PUB_TARGET="$PRIVATE"
  BEFORE="$(pub_hashes "$PRIVATE")"
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "same"
  pub_eq "$BEFORE" "$(pub_hashes "$PRIVATE")" "the private repository"
  PUB_TARGET=""
  PUB_SOURCE="$PUBLIC"
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "a private repository without -dev in its name: the exit code is 0"; fi
  expect_error_mentions "-dev"

  CURRENT="publish-public.sh: an annotated tag with the address of somebody else stops everything"
  pub_setup
  GIT_COMMITTER_NAME=Dev GIT_COMMITTER_EMAIL=dev@private.example git -C "$PUB/work" tag -a v1.1.1 -m "Version 1.1.1"
  git -C "$PUB/work" push -q origin v1.1.1
  pub_run v1.1.0
  if [ "$CODE" -ne 0 ]; then pass; else fail "the exit code is 0"; fi
  expect_error_mentions "tagger"
  pub_target_is_empty "after the annotated tag with a private address"

  CURRENT="publish-public.sh: a release that the public repository has is not made again"
  pub_setup
  mkdir -p "$FAKE_GH/releases/o__app/v1.1.0/assets"
  pub_run v1.1.0
  expect_code 0
  pub_out_has "already"
  pub_no_release_created
  pub_eq 4 "$(git -C "$PUBLIC" rev-list --count master)" "the number of the commits (the history is published all the same)"
else
  echo "skipped: the tests of publish-public.sh need git"
fi

echo
echo "passed: $PASSED, failed: $FAILED"
[ "$FAILED" -eq 0 ]
