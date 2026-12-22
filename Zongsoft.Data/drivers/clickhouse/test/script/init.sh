#!/bin/bash
set -e

until wget -qO- http://127.0.0.1:8123/ping >/dev/null; do
	sleep 1
done

CLICKHOUSE_PASSWORD=$(cat /tmp/test-credential)
export CLICKHOUSE_PASSWORD
clickhouse-client -q 'CREATE DATABASE IF NOT EXISTS zongsoft'
clickhouse-client -d zongsoft -q 'SELECT 1' >/dev/null
