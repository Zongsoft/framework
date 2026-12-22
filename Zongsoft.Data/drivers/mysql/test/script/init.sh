#!/bin/bash
set -e

export MYSQL_PWD="$(cat /tmp/test-credential)"
client=(mysql --protocol=TCP -h 127.0.0.1 -u "$MYSQL_USER" --default-character-set=utf8mb4 "$MYSQL_DATABASE")
until "${client[@]}" -e 'SELECT 1' >/dev/null 2>&1; do
	sleep 1
done

"${client[@]}" < /tmp/init.sql
"${client[@]}" -e 'SELECT 1 FROM Security_Member LIMIT 0'
