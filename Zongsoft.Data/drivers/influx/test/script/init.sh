#!/bin/bash
set -eo pipefail

until [ -s /tmp/test-credential ]; do
	sleep 1
done

INFLUXDB3_AUTH_TOKEN=$(cat /tmp/test-credential)
export INFLUXDB3_AUTH_TOKEN
until influxdb3 show databases >/dev/null 2>&1; do
	sleep 1
done

influxdb3 create database zongsoft
influxdb3 show databases --format csv | grep -x zongsoft >/dev/null
