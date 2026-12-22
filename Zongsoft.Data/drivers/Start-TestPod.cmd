@echo off
setlocal
set "container=zongsoft.data.test.%2-%2"
set "scripts=%~dp1script"
podman kube play "%~1" || exit /b 1

if exist "%scripts%\init.sql" (
	podman cp "%scripts%\init.sql" %container%:/tmp/init.sql || goto failed
)
podman exec -i %container% timeout 120 bash < "%scripts%\init.sh" || goto failed
echo %2 test database is ready.
exit /b 0

:failed
echo Failed to initialize %2 test database. 1>&2
podman kube down "%~1"
exit /b 1
