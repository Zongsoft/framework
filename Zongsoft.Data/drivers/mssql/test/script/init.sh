#!/bin/bash
set -eo pipefail

export SQLCMDPASSWORD="$(cat /tmp/sa-password)"
client=(/opt/mssql-tools18/bin/sqlcmd -S localhost -C -b)
until "${client[@]}" -U sa -Q 'SELECT 1' >/dev/null 2>&1; do
	sleep 1
done

rm /tmp/sa-password
(umask 077 && echo "Db!1$(cat /proc/sys/kernel/random/uuid)" > /tmp/test-credential)
export TEST_PASSWORD="$(cat /tmp/test-credential)"
"${client[@]}" -U sa <<'SQL'
CREATE DATABASE [zongsoft];
GO
ALTER DATABASE [zongsoft] SET READ_COMMITTED_SNAPSHOT ON;
CREATE LOGIN [program] WITH PASSWORD=N'$(TEST_PASSWORD)', DEFAULT_DATABASE=[zongsoft];
GO
USE [zongsoft];
CREATE USER [program] FOR LOGIN [program];
ALTER ROLE [db_owner] ADD MEMBER [program];
GO
SQL

export SQLCMDPASSWORD="$TEST_PASSWORD"
client+=(-U program -d zongsoft)
{
	echo 'SET ANSI_NULLS, ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, CONCAT_NULL_YIELDS_NULL, QUOTED_IDENTIFIER ON;'
	echo 'SET NUMERIC_ROUNDABORT OFF;'
	cat /tmp/init.sql
} | "${client[@]}"
"${client[@]}" -Q 'SELECT TOP (0) 1 FROM dbo.Security_Member' >/dev/null
