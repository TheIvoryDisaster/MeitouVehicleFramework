#!/usr/bin/env bash
# Decides whether a closed Claude branch (claude/*) may be deleted. Prints "delete" or "keep <reason>".
# Usage: claude-branch-check.sh <branch> [closed|sweep]
#   closed: its pull request has just closed (only open pull requests keep it).
#   sweep:  it is kept unless it has pull requests here and all of them are closed.
# Any branch that is the head of an open pull request here or in the repository this one is a fork of is kept,
# and so is any branch whose state can't be read: a failed lookup never deletes.
# Needs gh, GITHUB_REPOSITORY and GITHUB_REPOSITORY_OWNER.
set -u
branch=${1:?branch}
mode=${2:-closed}
repo=$GITHUB_REPOSITORY
owner=$GITHUB_REPOSITORY_OWNER

if [ "${branch#claude/}" = "$branch" ]; then echo "keep not a claude/ branch"; exit 0; fi

if [ "$mode" = sweep ]; then
  states=$(gh api "repos/$repo/pulls?state=all&head=$owner:$branch&per_page=100" --jq '[.[].state] | unique | join(",")') \
    || { echo "keep could not read its pull requests"; exit 0; }
  if [ -z "$states" ]; then echo "keep no pull request"; exit 0; fi
  if [ "$states" != closed ]; then echo "keep open pull request here"; exit 0; fi
else
  open=$(gh api "repos/$repo/pulls?state=open&head=$owner:$branch&per_page=100" --jq length) \
    || { echo "keep could not read its pull requests"; exit 0; }
  if [ "$open" != 0 ]; then echo "keep open pull request here"; exit 0; fi
fi

parent=$(gh api "repos/$repo" --jq '.parent.full_name // ""') || { echo "keep could not read the parent repository"; exit 0; }
if [ -n "$parent" ]; then
  upstream=$(gh api "repos/$parent/pulls?state=open&head=$owner:$branch&per_page=100" --jq length) \
    || { echo "keep could not read $parent's pull requests"; exit 0; }
  if [ "$upstream" != 0 ]; then echo "keep open pull request in $parent"; exit 0; fi
fi

echo delete
