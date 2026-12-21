#!/usr/bin/env bash
# Runs one listed production command as root, so the agent key needs no general sudo, docker, or env file access.
# A deploy takes only a newer commit on origin/main, because the checkout's scripts then run as root and a migration has no undo.
set -euo pipefail
export HOME=/root PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin

lock_file=/run/civic-lens-ops.lock
repository=/opt/civic-lens
compose=$repository/deploy/scripts/compose.sh
# The same file as $CIVIC_LENS_ROOT/env/compose.env in common.sh; sudo resets the environment, so the root is the default /srv/civic-lens.
image_tag_file=/srv/civic-lens/env/compose.env
git_root=(git -c "safe.directory=$repository" -C "$repository")

refuse() {
  echo "Refused. Listed commands:" >&2
  sed -n 's/^ *# usage: //p' "$0" >&2
  exit 2
}

number() { [[ ${1:-} =~ ^[1-9][0-9]{0,3}$ ]] || refuse; }

deploy() {
  [[ ${1:-} =~ ^[0-9a-f]{40}$ ]] || refuse
  "${git_root[@]}" fetch --quiet origin main 9>&-
  if ! "${git_root[@]}" merge-base --is-ancestor "$1" origin/main; then
    echo "$1 is not on origin/main." >&2
    exit 1
  fi
  if ! "${git_root[@]}" merge-base --is-ancestor HEAD "$1"; then
    echo "$1 is older than the checkout. A rollback stays with the owner." >&2
    exit 1
  fi
  "${git_root[@]}" checkout --quiet --detach "$1"
  "$repository/deploy/scripts/update.sh" "$1"
  cd "$repository"
  deploy/scripts/check-live.sh
}

# A deploy that fails after its migration leaves the old image tag, and an old worker must not run on the new schema.
start_worker() {
  local tag checkout
  tag=$(sed -n 's/^CIVIC_LENS_IMAGE_TAG=//p' "$image_tag_file") || exit 1
  checkout=$("${git_root[@]}" rev-parse HEAD)
  if [[ $tag != "$checkout" ]]; then
    echo "The images are tagged $tag, but the checkout is at $checkout. Ask the owner." >&2
    exit 1
  fi
  "$compose" up --detach worker
}

publish() {
  [[ ${1:-} =~ ^[A-Za-z0-9._-]{1,128}$ ]] || refuse
  local key=$1 option
  shift
  for option in "$@"; do
    [[ $option == --rewrite-entries ]] || refuse
  done
  "$compose" run --rm cli releases publish "$key" "$@"
}

if [[ $* != status && $* != "worker health" && $* != "release sizes" && $* != "backup status" ]]; then
  [[ -e $lock_file ]] || install -m 600 /dev/null "$lock_file"
  exec 9>"$lock_file"
  if ! flock --nonblock 9; then
    echo "Another listed command is running. Wait for it to finish." >&2
    exit 1
  fi
fi

case "$*" in
  # usage: status
  status) "$compose" ps --all ;;
  # usage: release sizes
  "release sizes") cd /srv/civic-lens/releases/releases; du -sB1 [0-9]* ;;
  # usage: deploy <full commit SHA on origin/main>
  "deploy "*) [[ $# -eq 2 ]] || refuse; deploy "$2" ;;
  # usage: db migrate
  "db migrate") "$compose" run --rm cli db migrate ;;
  # usage: worker health
  "worker health") "$compose" run --rm cli worker health ;;
  # usage: worker stop
  "worker stop") "$compose" stop worker ;;
  # usage: worker start
  "worker start") start_worker ;;
  # usage: backup
  backup) systemctl start civic-lens-backup.service ;;
  # usage: backup status
  "backup status")
    systemctl show civic-lens-backup.service -p ActiveState -p Result -p ExecMainExitTimestamp
    echo "LastSuccess=$(cat /srv/civic-lens/backup/last-success)"
    ;;
  # usage: check live
  "check live") cd "$repository"; deploy/scripts/check-live.sh ;;
  # usage: analyses redraft --stale [actions|votes|statements|document-changes|briefs]
  "analyses redraft --stale"|"analyses redraft --stale actions"|"analyses redraft --stale votes"|"analyses redraft --stale statements"|"analyses redraft --stale document-changes"|"analyses redraft --stale briefs")
    "$compose" run --rm cli analyses redraft --stale "${@:4}"
    ;;
  # usage: bills subjects backfill <count>
  "bills subjects backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli bills subjects backfill "$4"
    ;;
  # usage: bills actions backfill <count> [cursor]
  "bills actions backfill "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == bills && $2 == actions && $3 == backfill ]] || refuse
    number "$4"
    "$compose" run --rm cli bills actions backfill "$4" "${@:5}"
    ;;
  # usage: bills status backfill <count>
  "bills status backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli bills status backfill "$4"
    ;;
  # usage: actions revisions backfill <count>
  "actions revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli actions revisions backfill "$4"
    ;;
  # usage: actions revisions verify
  "actions revisions verify") "$compose" run --rm cli actions revisions verify ;;
  # usage: relationships revisions backfill <count>
  "relationships revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli relationships revisions backfill "$4"
    ;;
  # usage: relationships revisions verify
  "relationships revisions verify") "$compose" run --rm cli relationships revisions verify ;;
  # usage: statements revisions backfill <count>
  "statements revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli statements revisions backfill "$4"
    ;;
  # usage: statements revisions verify
  "statements revisions verify") "$compose" run --rm cli statements revisions verify ;;
  # usage: executive-actions revisions backfill <count>
  "executive-actions revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli executive-actions revisions backfill "$4"
    ;;
  # usage: executive-actions revisions verify
  "executive-actions revisions verify") "$compose" run --rm cli executive-actions revisions verify ;;
  # usage: brief revisions backfill <count>
  "brief revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli brief revisions backfill "$4"
    ;;
  # usage: brief revisions verify
  "brief revisions verify") "$compose" run --rm cli brief revisions verify ;;
  # usage: document-changes revisions backfill <count>
  "document-changes revisions backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli document-changes revisions backfill "$4"
    ;;
  # usage: document-changes revisions verify
  "document-changes revisions verify") "$compose" run --rm cli document-changes revisions verify ;;
  # usage: releases first-published backfill
  "releases first-published backfill") "$compose" run --rm cli releases first-published backfill ;;
  # usage: releases entries backfill <count>
  "releases entries backfill "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli releases entries backfill "$4"
    ;;
  # usage: releases retired prune <count>
  "releases retired prune "*)
    [[ $# -eq 4 ]] || refuse
    number "$4"
    "$compose" run --rm cli releases retired prune "$4"
    ;;
  # usage: releases entries verify
  "releases entries verify") "$compose" run --rm cli releases entries verify ;;
  # usage: releases columns backfill
  "releases columns backfill") "$compose" run --rm cli releases columns backfill ;;
  # usage: releases counts backfill <count> [cursor]
  "releases counts backfill "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == releases && $2 == counts && $3 == backfill ]] || refuse
    number "$4"
    "$compose" run --rm cli releases counts backfill "$4" "${@:5}"
    ;;
  # usage: releases counts verify <count> [cursor]
  "releases counts verify "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == releases && $2 == counts && $3 == verify ]] || refuse
    number "$4"
    "$compose" run --rm cli releases counts verify "$4" "${@:5}"
    ;;
  # usage: releases tallies verify <count> [cursor]
  "releases tallies verify "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == releases && $2 == tallies && $3 == verify ]] || refuse
    number "$4"
    "$compose" run --rm cli releases tallies verify "$4" "${@:5}"
    ;;
  # usage: votes text backfill <count> [cursor]
  "votes text backfill "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == votes && $2 == text && $3 == backfill ]] || refuse
    number "$4"
    "$compose" run --rm cli votes text backfill "$4" "${@:5}"
    ;;
  # usage: actions text backfill <count> [cursor]
  "actions text backfill "*)
    [[ $# -eq 4 || $# -eq 5 ]] || refuse
    [[ $1 == actions && $2 == text && $3 == backfill ]] || refuse
    number "$4"
    "$compose" run --rm cli actions text backfill "$4" "${@:5}"
    ;;
  # usage: releases publish <key> [--rewrite-entries]
  "releases publish "*) shift 2; publish "$@" ;;
  *) refuse ;;
esac
