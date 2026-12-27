#!/bin/sh
# Copies the database once a day, and puts a copy back. docker-compose.yml runs it; the README explains the commands.
#   sh backup.sh            one copy a day, for ever
#   sh backup.sh save       a copy now, replacing today's
#   sh backup.sh restore F  the database goes back to what copy F has
set -eu
umask 077
dir=${BACKUP_DIR:-/copias}
keep=14

# A copy counts only when it is complete and can be read. Joined with && because "set -e" does not work inside "if".
dump() {
  pg_dump --format=custom --file="$1.tmp" && pg_restore --list "$1.tmp" >/dev/null && mv "$1.tmp" "$1"
}
prune() { ls -1t "$dir"/$1-*.dump 2>/dev/null | tail -n +$(($2 + 1)) | while read -r old; do rm -- "$old"; done; }
save() { dump "$dir/condomix-$(date +%F).dump" && prune condomix $keep && echo "Copy saved: condomix-$(date +%F).dump"; }
ready() { [ "$(psql -tAc "SELECT to_regclass('\"Companies\"') IS NOT NULL" 2>/dev/null)" = t ]; }

case "${1:-daily}" in
  daily)
    while :; do
      wait=3600
      if [ ! -e "$dir/condomix-$(date +%F).dump" ]; then
        if ! ready; then wait=30 # The app has not created the tables yet.
        elif ! save; then echo "The copy failed. Trying again in 10 minutes." >&2; wait=600; fi
      fi
      sleep $wait
    done ;;
  save) save ;;
  restore)
    file="$dir/$(basename "${2:?Say which copy to restore}")"
    sql=$(mktemp)
    trap 'rm -f "$sql"' EXIT
    # Read the whole copy first, so a damaged one never touches the database.
    pg_restore --file="$sql" "$file"
    if ready; then
      dump "$dir/antes-de-repor-$(date +%F-%Hh%Mm%S).dump"
      prune antes-de-repor 3
    fi
    # One transaction: it ends with everything restored or with nothing changed.
    {
      echo 'SET client_min_messages = warning; BEGIN;'
      echo "DO \$\$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'condomix_app') THEN CREATE ROLE condomix_app NOLOGIN; END IF; END \$\$;"
      echo 'GRANT condomix_app TO CURRENT_USER;'
      echo 'DROP SCHEMA public CASCADE; CREATE SCHEMA public AUTHORIZATION pg_database_owner; GRANT USAGE ON SCHEMA public TO PUBLIC;'
      cat "$sql"
      echo 'COMMIT;'
    } | psql --quiet --no-psqlrc --set=ON_ERROR_STOP=1 >/dev/null
    echo "Restored: $(basename "$file")" ;;
  *) echo "Unknown command: $1" >&2; exit 1 ;;
esac
