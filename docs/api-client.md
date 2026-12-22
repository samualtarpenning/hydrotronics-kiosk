# API client

`Hydroponics.ApiClient` speaks the UI API contract. There is no `/api/v1` prefix. JSON is camelCase. Timestamps are UTC. Temperatures are degrees Celsius in every numeric field, including profile units written `degC`. The UI converts those to °F and ignores `displayUnit` when it says C.

Every `/api` request can send `X-Api-Key`. The client also sends `X-Api-Contract: ui-v3`. GET calls retry up to 3 times. POST, PUT, and DELETE are not retried. `HttpClient.Timeout` is infinite because the resilience pipeline owns the timeout.

`installed` is its own boolean. It is not a status. Status values are `notInstalled`, `noData`, `offline`, `fault`, `ok`, `low`, `high`, and `critical`.

## Routes the screens call

| Screen | Call |
|---|---|
| Home, Controls, Alarms | `GET /api/dashboard` |
| Trends | `GET /api/history?metric=&range=24h\|7d\|30d` |
| Manual override | `POST /api/actuators/{id}/override` and `DELETE` the same path |
| Timed command | `POST /api/actuators/{id}/commands` with `{ on, durationSeconds, reason }` |
| System | `GET /api/system/status` (the System tile shows `serverVersion`, formatted as `v4.0.0`). Optional `time` is the server clock. `GET /api/dashboard` may include the same `serverVersion`. |
| System time | `GET /api/system/time` and `PUT /api/system/time`. The clock on screen is that payload, ticked forward from `serverUtc`. |
| Profile editor | `GET /api/profile`, `PUT /api/profile/setpoints`, `POST /api/profile/restore-defaults` |
| Calibration | `GET /api/calibration-wizard` |
| Acknowledge | `POST /api/alerts/{id}/acknowledge` |

A 30 minute override omits `durationSeconds`. One hour sends `durationSeconds: 3600`. Until Auto sends `untilAuto: true` and omits `durationSeconds`. The UI shows `remainingSeconds`, or the words "Until Auto" when `untilAuto` is true.

Home tiles use `targetStage` (`fruiting`), not `activeStage`. Each metric `days` array has 14 entries, oldest first. `dailyStatusRule` stays `proposed`.

## SignalR `/hubs/live`

`ReadingsReceived` (`Reading[]`), `ActuatorStateChanged` (`Actuator`), `DeviceStatusChanged` (`Device`), `AlertRaised` (`Alert`), `TimersUpdated` (`Timer[]`), `SystemStatusUpdated` (the system status body, including `serverVersion`, pushed to the caller on connect and reconnect), `LatchesUpdated` (`Latch[]`), `RestartRecorded` (one restart-log row), `TimeUpdated` (the server clock, also sent to the caller on connect).

## Errors

| Status | Exception |
|---|---|
| 404 | `HydroponicsNotFoundException` |
| 409 | `HydroponicsConflictException` |
| other non-2xx | `HydroponicsApiException` |

The mock returns the same documents so the screens run without the controller. Its home payload is a populated fruiting day (the design sample). The contract's own dashboard example is the empty `starting` state, before any reading has arrived.
