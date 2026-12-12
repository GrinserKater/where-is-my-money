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
else
  echo "skipped: the tests of the workflow need ruby"
fi

echo
echo "passed: $PASSED, failed: $FAILED"
[ "$FAILED" -eq 0 ]
