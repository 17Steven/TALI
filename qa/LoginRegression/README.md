# Login regression checks

Run `dotnet run --project qa/LoginRegression/LoginRegression.csproj -c Release` from the repository root.

The harness links the production login page, MAUI controls, auth service and customer messages. Platform boundaries use isolated substitutes. It verifies immediate progress, duplicate submission prevention, navigation, error feedback, retry, configuration/storage failures, token persistence, refresh, caller cancellation and the actual 45-second transport deadline. It also checks structured DNS/TLS/HTTP classifications, public settings probes, preserved sessions and the exact privacy allowlist used by the clipboard action. No real credentials, cloud writes or device data are used.

This is a headless behavior/transport check. It does not establish Android rendering, device keystore behavior or successful login with a real account. The original progress regression is recorded in `artifacts/login-fix-regression-baseline.log`. Version 1.9 also reproduced a misleading network message for a local keystore cancellation; run that focused regression with `-- --stage-baseline`. Its before/after evidence is in `artifacts/login-stage-regression-red.log` and `artifacts/login-stage-regression-green.log`. Current combined execution evidence is in `artifacts/login-diagnostics-regression-final.log`.
