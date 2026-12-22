#!/bin/bash
set -eo pipefail

# A successful ping does not guarantee that the data node can allocate vgroups.
until curl -fs http://127.0.0.1:6041/-/ping >/dev/null && taos -s 'SHOW DNODES;' | grep -w ready >/dev/null; do
	sleep 1
done

# taos can return zero even when a statement fails.
output=$(taos -f /tmp/init.sql 2>&1)
if grep -i 'DB error:' <<< "$output" >&2; then
	exit 1
fi

password="Db!1$(head -c 16 /proc/sys/kernel/random/uuid)"
if ! taos -s "CREATE USER program PASS '$password';" 2>&1 | grep 'Create OK' >/dev/null; then
	echo 'Failed to create the TDengine test user.' >&2
	exit 1
fi
(umask 077 && echo "$password" > /tmp/test-credential)

stables=$(taos -u program -p"$password" -s 'SHOW zongsoft.STABLES;')
expected=$(awk -F'`' '/^CREATE STABLE/ {print $2}' /tmp/init.sql)
test -n "$expected"
for name in $expected; do
	if ! grep -iwq "$name" <<< "$stables"; then
		echo "Missing stable: $name" >&2
		exit 1
	fi
done
