#!/bin/bash
set -e

export PGPASSWORD="$(cat /tmp/test-credential)"
client=(psql -X -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1)
until "${client[@]}" -c 'SELECT 1' >/dev/null 2>&1; do
	sleep 1
done

"${client[@]}" -q -f /tmp/init.sql
"${client[@]}" -c 'SELECT 1 FROM "Security_Member" LIMIT 0' >/dev/null
