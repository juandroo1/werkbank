# Access log format

The timetable API writes one line per request, in the combined log format of nginx with one extra field at the end:

```
203.0.113.5 - - [04/Dec/2026:08:15:02 +0100] "GET /api/stops/1234/departures?limit=5 HTTP/1.1" 200 512 "-" "BernMobil/3.2 (Android 14)" rt=0.084
```

| Field | Example | Meaning |
|---|---|---|
| client address | `203.0.113.5` | IPv4 or IPv6 |
| identity, user | `- -` | always `-` |
| time | `[04/Dec/2026:08:15:02 +0100]` | local time with UTC offset |
| request | `"GET /api/... HTTP/1.1"` | method, target with query, protocol |
| status | `200` | HTTP status |
| size | `512` | bytes of the body, `-` if none |
| referer | `"-"` | |
| user agent | `"BernMobil/3.2 (Android 14)"` | |
| response time | `rt=0.084` | seconds, with millisecond precision; `rt=-` if the upstream did not answer |

Since release 2026.11 every line has the response time. Older logs, and the logs of the health check proxy, end after
the user agent. Both forms appear in the same file around the switch.
