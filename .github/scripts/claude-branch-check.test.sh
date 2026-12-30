#!/usr/bin/env bash
# Tests claude-branch-check.sh against a stand-in gh that answers from the FAKE_* variables.
set -u
here=$(cd "$(dirname "$0")" && pwd)
bin=$(mktemp -d)
trap 'rm -rf "$bin"' EXIT
cat > "$bin/gh" <<'GH'
#!/usr/bin/env bash
# Stand-in for `gh api <path> --jq <filter>`: picks an answer by the path; FAIL_* makes that lookup fail.
path=$2
case "$path" in
  repos/up/stream/pulls*) [ -n "${FAIL_UPSTREAM:-}" ] && exit 1; echo "${FAKE_UPSTREAM_OPEN:-0}" ;;
  repos/own/fork/pulls\?state=open*) [ -n "${FAIL_HERE:-}" ] && exit 1; echo "${FAKE_HERE_OPEN:-0}" ;;
  repos/own/fork/pulls\?state=all*) [ -n "${FAIL_HERE:-}" ] && exit 1; echo "${FAKE_HERE_STATES-closed}" ;;
  repos/own/fork) [ -n "${FAIL_PARENT:-}" ] && exit 1; echo "${FAKE_PARENT-up/stream}" ;;
  *) echo "unexpected gh api $path" >&2; exit 2 ;;
esac
GH
chmod +x "$bin/gh"
export PATH="$bin:$PATH" GITHUB_REPOSITORY=own/fork GITHUB_REPOSITORY_OWNER=own

failed=0
check() { # check <expected prefix> <description> <env assignments...> -- <args>
  local want=$1 what=$2; shift 2
  local envs=(); while [ "$1" != -- ]; do envs+=("$1"); shift; done; shift
  local got; got=$(env "${envs[@]}" "$here/claude-branch-check.sh" "$@")
  if [ "${got#"$want"}" = "$got" ]; then echo "FAIL $what: got '$got', want '$want...'"; failed=1; else echo "ok   $what"; fi
}

check delete "closed, nothing open anywhere"            -- claude/a
check "keep open pull request here" "open PR in the fork" FAKE_HERE_OPEN=1 -- claude/a
check "keep open pull request in up/stream" "open PR upstream" FAKE_UPSTREAM_OPEN=1 -- claude/a
check "keep could not read up/stream" "upstream lookup fails" FAIL_UPSTREAM=1 -- claude/a
check "keep could not read the parent" "parent lookup fails" FAIL_PARENT=1 -- claude/a
check "keep could not read its pull" "fork lookup fails" FAIL_HERE=1 -- claude/a
check delete "not a fork: no upstream lookup" FAKE_PARENT= FAIL_UPSTREAM=1 -- claude/a
check "keep not a claude/" "other branches never" -- fork
check delete "sweep, all closed" -- claude/a sweep
check "keep no pull request" "sweep, no PR" FAKE_HERE_STATES= -- claude/a sweep
check "keep open pull request here" "sweep, one still open" FAKE_HERE_STATES=closed,open -- claude/a sweep
check "keep open pull request in up/stream" "sweep, open upstream" FAKE_UPSTREAM_OPEN=2 -- claude/a sweep
exit $failed
