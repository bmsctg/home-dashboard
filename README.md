# Home dashboard

A self-hosted dashboard for the TV and phones: SL departures, calendar, SMHI weather, electricity spot prices with
the cheapest hours, reminders, a shared shopping list, power use, waste collection, sunrise and sunset, the week number,
alert banners and night dimming. It runs as a Windows service on the same laptop as the TV MCP server, and Claude can
put it on the TV with the `show_dashboard` tool.

![layout](docs/tv.png)

## What is on it

| Tile | Source | Key needed | Refresh |
| --- | --- | --- | --- |
| Departures | SL Transport API (Trafiklab), `transport.integration.sl.se/v1` | No | 30 s |
| Weather | SMHI open data, point forecast SNOW1gv1 (`snow1g/version/1`) | No | 15 min |
| Calendar | Private iCal (ICS) links from Outlook and Google. Hidden until a link is set | The link is the secret | 10 min |
| Electricity price | elprisetjustnu.se, Nord Pool day-ahead, 15-minute prices averaged per hour | No | 5 min |
| Reminders | Local JSON file, editable from the phone and by Claude | No | on change |
| Shopping list | Local JSON file shared by the family: add, check off and remove from any phone; live on the TV | No | on change |
| Power use | HomeWizard P1 meter on the LAN (`/api/v1/data`): now, today, this week, this month | No | 10 s |
| Smart plugs | Tuya Wi-Fi plugs on the LAN (local protocol 3.3/3.4, no cloud): switch on/off, power, today, this month. Hidden until plugs are set up | Each plug's local key | 10 s |
| Waste collection | SRV återvinning pickup calendar by address (Exempelvägen 10, Tungelsta), or manual schedules | No | 1 h |
| Header | Clock, date, ISO week, sunrise and sunset (computed locally), current weather | No | 1 min |
| Prayer times | Today's times from IFIS (islamiskaforbundet.se/bonetider) in the header, current prayer highlighted | No | 1 min (page re-read every 6 h) |
| Alerts | Rules over the other tiles: cancelled or late trains, expensive power now or soon, cheapest window starting, frost, severe weather, bins tomorrow, overdue reminders | No | 30 s |

On a phone or tablet, **⟳ One at a time** in the header shows a single widget below the clock and prayer times and
moves to the next one every 15 seconds (10, 15, 30 or 60, chosen under the widget). Swipe, tap the dots or use the
arrow keys to move yourself; after that, or while typing, it stays put for a minute. **▦ Show all** goes back to the
scrolling page. Each screen remembers its own choice; `?layout=slides` or `?layout=all` in the address sets it for a
kiosk. The TV view (`?view=tv`) is not affected.

Night mode dims the screen between `Display:NightStart` and `Display:NightEnd` (22:30–06:30 by default) .
`?night=off` disables it for one screen.

## Design

```
                       ┌──────────────── HomeDashboard (Windows service, :5124) ─────────────────┐
 SL / SMHI / elpris /  │  IWidgetProvider (one per tile) ──► WidgetRefreshService ──► IWidgetStore │
 ICS / meter ──────────┼─►  Transit, Weather, Calendar,      (loop per provider,     (latest       │
                       │    ElectricityPrice, Consumption,    timeout, stale-on-      snapshot)    │
                       │    Reminders, Waste,                 error, on-demand            │        │
                       │    Today, Alerts (IAlertRule[])      trigger)                    ▼        │
                       │                                                  IWidgetPublisher (SignalR)│
                       │  REST: /api/widgets, /api/reminders, /api/shopping                         │
                       │  NetworkAccessMiddleware: loopback, LAN, Tailscale only                    │
                       └──────────────────────────────────────────────────────────────────────────┘
                                ▲ reminders API (localhost)                     ▲ http://<laptop-ip>:5124/?view=tv
                       TvMcp server: show_dashboard, add/list/complete_reminder ─┘ via adb "am start"
```

- **One provider per source** (`IWidgetProvider`). A provider only fetches and shapes data. It never schedules,
  caches or pushes; `WidgetRefreshService` does that for all of them. Adding a tile is one class plus one line in
  `Hosting/ServiceCollectionExtensions.cs`.
- **Failure isolation.** Each provider has its own loop and timeout. A failed refresh keeps the last good data,
  marks the tile *stale* with a short reason, and never affects other tiles. Missing configuration shows a
  *not configured* tile that says which setting to add. Within transit and calendar, one bad stop or feed does not
  hide the others.
- **Push, not poll.** Browsers connect to a SignalR hub, get every cached snapshot on connect, then each change.
  They reconnect with backoff, and the TV page reloads itself once a day.
- **Pure logic is separate from I/O**: price analysis (`PriceAnalyzer`), SMHI parsing and condensing, ICS expansion,
  SL mapping, the solar calculator and the alert rules are static or stateless and fully unit-tested.
- **Typed HTTP clients** use the standard resilience pipeline (retry, circuit breaker, timeouts) and a generic
  User-Agent. Calendar URLs are never logged, since the URL is the secret.
- **Strategy for the meter** (`IConsumptionSource`), chosen by `Consumption:Source`.
- **Alerts are open for extension**: implement `IAlertRule` and register it.

## Prerequisites

- The laptop that already runs the TV MCP server, with the .NET 10 SDK.
- A browser on the TV. Many Android TVs ship without one: install one from the Play Store, then note its package
  name with `C:\platform-tools\adb.exe shell pm list packages` (see [TV](#3-put-it-on-the-tv)).
- Optional: Tailscale (already installed for the TV MCP server), for phone access away from home.

## Configuration

`src/HomeDashboard/appsettings.json` holds non-secret defaults. Anything can be overridden with an environment
variable prefixed `HOMEDASH_` (use `__` for nesting), or with user secrets when running locally. The install script
writes secrets to the service's own environment, which only admins can read.

### Home and display

| Setting | Default | Notes |
| --- | --- | --- |
| `Home:Latitude` / `Home:Longitude` | `59.1027` / `18.0465` | Tungelsta. **Guess**: set your exact position for weather and sun times |
| `Home:TimeZone` | `Europe/Stockholm` | |
| `Display:NightStart` / `NightEnd` | `22:30` / `06:30` | Equal values turn night mode off |
| `Display:Locale` | `sv-SE` | Date and number format in the browser |
| `NetworkAccess:AllowedNetworks` | empty = loopback, private LANs, Tailscale | CIDR list; replaces the default when set |

### Departures (SL)

No key is needed: Trafiklab's SL Transport API is open. Stops are matched **by name** against SL's site list at
startup, so you do not need to look up ids.

```json
"Transit": {
  "Stops": [
    { "Name": "Tungelsta", "Label": "Pendeltåg · Tungelsta", "TransportModes": [ "TRAIN" ] },
    { "Name": "Tungelsta skola", "Label": "Buss · Tungelsta skola", "TransportModes": [ "BUS" ] }
  ]
}
```

- **Guess:** the SL site names `Tungelsta` (station) and `Tungelsta skola` (bus stop). If a name does not match, the
  tile says so and lists similar names with their ids, for example `No SL stop named 'X'. Similar: Tungelsta (9xxx), …`.
  Copy the right name, or set `SiteId` to skip the lookup.
- `Lines` (e.g. `["43"]`) and `DirectionCode` (`1` or `2`) narrow a stop further. `MaxDepartures` defaults to 6.
- **Where is it?** A departure at least `LocateWhenLateMinutes` (default 2) late gets a 📍 line, for example *Between Handen and
  Västerhaninge · Västerhaninge 19:04*. SL's open API has no GPS positions, so this is worked out from which of the
  stop's `TrackStops` still expect the same journey. List SL site names along your lines, for both directions. While
  something is late each one costs about a request a minute; an empty list turns it off.
- Cancelled departures are struck through and marked *Inställd*; delays show as `+6`; disruption messages show
  under the stop and as banners.

### Weather (SMHI)

No key. Uses `Home:Latitude/Longitude` and the SNOW1gv1 point forecast (the old PMP3gv2 API was retired on
31 March 2026). `Weather:HourlyCount` and `DailyCount` control how much is shown.

- **Feels like.** SMHI's forecast has no "feels like" value, so it is calculated from temperature, wind and humidity:
  wind chill at 10 °C and below with some wind (the JAG/TI formula SMHI uses), and the heat index from 27 °C when it
  is humid. It shows under the current temperature, and as a small number under each hour, only when it differs.

### Calendar (Outlook and Google)

Both are read through their **private iCal links**. This needs no app registration or OAuth, and supports
recurring events, exceptions and time zones.

- **Outlook** (outlook.com or Microsoft 365, on the web): Settings → Calendar → Shared calendars →
  *Publish a calendar* → choose the calendar and *Can view all details* → Publish → copy the **ICS** link.
  `webcal://` links work too.
- **Google**: Google Calendar on the web → Settings → *Settings for my calendars* → pick the calendar →
  *Integrate calendar* → copy **Secret address in iCal format**.

Pass them to the install script (`-OutlookIcsUrl`, `-GoogleIcsUrl`), or set `HOMEDASH_Calendar__Feeds__Outlook__Url` and
`HOMEDASH_Calendar__Feeds__Google__Url`. More calendars: add any name under `Calendar:Feeds` with a `Url` and a `Color`.
Treat these links like passwords: anyone with one can read that calendar. You can reset them from the same settings
pages.

Published feeds can lag behind the live calendar by minutes to hours (the provider decides). If that matters, the
upgrade path is a Microsoft Graph or Google Calendar API provider behind the same tile.

### Reminders

Kept in `reminders.json` in the data folder (`C:\ProgramData\HomeDashboard` when installed). Three ways to use them:

- **On the phone**: the form under the reminders tile; tap the circle to complete one.
- **Through Claude**: the TV MCP connector now has `add_reminder`, `list_reminders` and `complete_reminder`, so
  "remind me to book the laundry room on Friday" works from the Claude app.
- **The API**: `GET/POST /api/reminders`, `POST /api/reminders/{id}/complete`, `DELETE /api/reminders/{id}`.

Completed reminders are kept for a week, then pruned. Microsoft To Do or Google Tasks sync could be added later as
another `IReminderStore`.

### Shopping list

One list for the whole family, kept in `shopping-list.json` in the data folder.

- **On the phone**: type an item (and an optional quantity such as `2` or `1 kg`) under the shopping tile and press
  Add; the field stays focused for the next item. Tap the square when it is in the basket, `×` to remove it. Bought
  items move to *In the basket*, where a tap puts one back and *Clear* empties the section.
- **Live everywhere**: each change refreshes the tile at once and SignalR pushes it to every open screen, so the TV
  and the other phones update within a second. If a phone has lost live push, it reloads after its own change.
- **No duplicates**: adding `milk` when `Milk` is already there (or was bought) reuses that entry, unchecks it and
  takes the new quantity if one is given.
- **Through Claude**: the TV MCP connector has `add_shopping_item`, `list_shopping_items`, `check_shopping_item` and
  `remove_shopping_item`.
- **The API**: `GET/POST /api/shopping`, `POST /api/shopping/{id}/check`, `POST /api/shopping/{id}/uncheck`,
  `DELETE /api/shopping/{id}`, `DELETE /api/shopping/checked`. POST answers 201 for a new item and 200 for an existing one.

Bought items are kept for two days, then pruned. On the TV the tile is read-only.

### Electricity price (SE3)

No key. Prices from elprisetjustnu.se are spot prices **without** VAT and fees; tomorrow's arrive after about 13:00.

| Setting | Default | Notes |
| --- | --- | --- |
| `ElectricityPrice:Area` | `SE3` | |
| `IncludeVat` / `VatPercent` | `true` / `25` | Shows prices with VAT, like the supplier apps |
| `MarkupSekPerKwh` | `0` | Add your supplier markup, energy tax and grid transfer fee per kWh to see the real price |
| `CheapWindowHours` | `3` | Length of the "cheapest window" still ahead (washing machine, dishwasher, car) |
| `CheapRatio` / `ExpensiveRatio` | `0.8` / `1.25` | Relative to the day's average |
| `ExpensiveFloorSekPerKwh` | `1.0` | Never flag an hour as expensive below this |

The chart shows today and tomorrow per hour: green is cheap, blue normal, red expensive, the outlined bar is now and
the green line marks the cheapest window. Hover or tap a bar for its price.

### Electricity consumption

Read from your **HomeWizard P1 meter** at `192.168.0.23`. `http://192.168.0.23/api` only returns device information
(product type, firmware, `api_version`); the readings are at **`http://192.168.0.23/api/v1/data`**
(`active_power_w`, `total_power_import_kwh`, or the T1/T2 tariff counters on firmware that omits the total). The
"Local API" switch in the HomeWizard Energy app must be on.

```json
"Consumption": { "Source": "HomeWizard", "HomeWizardHost": "192.168.0.23" }
```

The tile shows:

- **Now**: live power every 10 seconds (shown as *exporting* if negative, e.g. with solar panels).
- **Today**, **This week** (ISO week, from Monday) and **This month**.

The meter only reports a lifetime counter, so the dashboard stores the counter at the first reading of each day in
`meter-history.json` in the data folder and subtracts. On the first day it shows *since HH:mm*; week and month become
complete from the first Monday and the 1st of the month after installation. Give the meter a DHCP reservation in the
router so its address stays the same.

Other meters fit behind `IConsumptionSource` the same way: Tibber Pulse (GraphQL API with a token), Homey or Home
Assistant (their local APIs). Most grid operators have no public API.

### Smart plugs (Tuya)

Switches Tuya / Smart Life Wi-Fi plugs and shows what they use, directly over the home network: no Tuya cloud,
instant, and it keeps working without internet. Protocol 3.3 and 3.4 plugs are supported (most plugs sold until 2024).

**Set up:** every plug has a secret 16-character *local key*, which the Smart Life app does not show. Get it once
from a free Tuya developer account (iot.tuya.com: create a *Smart Home* cloud project in your app's data center,
link your app under *Devices → Link App Account* by scanning the QR code, then *API Explorer → Device Management →
Query Device Details* shows `local_key` for each device id), or with
[tinytuya](https://github.com/jasonacox/tinytuya)'s `python -m tinytuya wizard`. Then, on the dashboard PC:

```powershell
# Installed service (PowerShell as administrator): stores the keys in the service's settings and restarts it
.\scripts\set-plug-keys.ps1
# Running from source (run-local.ps1): stores them in your user secrets
.\scripts\set-plug-keys.ps1 -UserSecrets
# Either way, -DevicesJson <path> reads names and keys from tinytuya's devices.json instead of asking
```

It finds the plugs on the network, asks for a name and the key of each (typed hidden), and saves them with the
plug's current address. Removing a plug from the app and adding it again gives it a new key: run it again then.

The tile shows, per plug:

- **On/off switch** on phones and tablets. The TV only shows *On* / *Off*, so a stray remote press cannot cut power.
- **Power now**, current and voltage, every 10 seconds.
- **Today** and **This month** in kWh. Plugs keep no history, so this is power added up over time while the dashboard
  reads them, stored in `plug-energy.json` in the data folder; *Counting since …* shows until a whole month is
  covered. Gaps over 2 minutes (plug unplugged, dashboard stopped) count as unknown, not as use.
- Plugs without a meter (switch only) say *No energy meter*.

The service follows each plug's own broadcasts (UDP 6666/6667), so a new address from the router is picked up by
itself; the helper adds a firewall rule for those, from the local network on the Private profile only. Plugs only
accept a few connections at a time: if one shows *Not reachable* while the Smart Life app works, close other local
tools (Home Assistant, tinytuya scripts) that keep a connection open. Plugs using another data-point layout can set
`Plugs:SwitchDp`, `PowerDp`, `CurrentDp` and `VoltageDp` (defaults 1, 19, 18, 20).

`POST /api/plugs/{id}/on` and `/off` switch a plug from scripts.

### Waste collection

Collection days come from **SRV återvinning**, which collects waste in Haninge (also Huddinge, Botkyrka, Nynäshamn
and Salem). The widget makes the same address search as SRV's page
[När hämtar vi ditt avfall?](https://www.srvatervinning.se/avfallshamtning/nar-hamtar-vi-ditt-avfall) and shows the
next pickup for each bin:

```json
"Waste": {
  "Source": "Srv",
  "Srv": { "Address": "Exempelvägen 10", "City": "TUNGELSTA" },
  "Icons": { "kärl 1": "♻️", "kärl 2": "📦" }
}
```

- `Address` is the street and number without postal code or city; `City` picks the right town when the street name
  exists in several places. If SRV finds nothing, the tile says so.
- Bin names are SRV's own, for example *Matavfall*, *Restavfall* or *Kärl 370 liter fyrfack kärl 1*. Icons are guessed
  from the name; override them with `Icons` (keys match any part of the name).
- A banner appears the day before and on the day.
- No SRV account or key is needed. The endpoint is not a documented public API (it is what SRV's site and the Home
  Assistant *waste_collection_schedule* integration use), so if SRV changes it, the tile goes stale and you can switch
  to `"Source": "Manual"` with repeating schedules:

```json
"Waste": {
  "Source": "Manual",
  "Schedules": [ { "Name": "Mat & restavfall", "Icon": "🗑️", "FirstDate": "2026-12-02", "IntervalWeeks": 2 } ]
}
```

### Prayer times (IFIS)

Today's Fajr, Shuruk, Dhohr, Asr, Magrib and Isha are shown in the header next to sunrise and sunset. The prayer
whose time has started is highlighted until the next one starts, with a countdown to the next prayer:

- Fajr is current from Fajr until Shuruk. Shuruk is sunrise, not a prayer, so nothing is highlighted from Shuruk
  until Dhohr.
- Isha stays current through the night until the next Fajr.

The times come from [Islamiska Förbundet](https://www.islamiskaforbundet.se/bonetider/). The server downloads that
page, finds the monthly table by its column names (Dat, Fajr, Shuruk, Dhohr, Asr, Magrib, Isha), keeps the month in
memory and reads the page again every 6 hours or when the day is missing. No key is needed.

```json
"PrayerTimes": {
  "Url": "https://www.islamiskaforbundet.se/bonetider/",
  "City": "Stockholm"
}
```

`City` is only the label on the tile. Which city's table you get is decided by `Url`. Haninge is not in IFIS's city
list, so the default page (Stockholm) is used. If IFIS gives another city its own address, put that address in `Url`.


#### Adhan

Put a recording in the data folder (`C:\ProgramData\HomeDashboard` when installed): `adhan.mp3` for every prayer and,
optionally, `adhan-fajr.mp3` for Fajr. `.m4a`, `.ogg` and `.wav` work too. The recordings are not in this repository;
use one you are allowed to use. A **🔕 Adhan off** button then appears next to the prayer times.

- **Per screen, off by default.** Each browser remembers its own setting, so turn it on only where you want sound,
  for example the TV. It plays once at each of the five prayers (not Shuruk), up to 3 minutes late if the screen was
  asleep. **⏹ Stop adhan** stops it.
- Browsers only allow sound once someone has used the page. A tap or a TV remote key press after loading is enough. If
  a screen was not touched, it shows **🔊 Play adhan** at prayer time instead; press it to play.


## 1. Run it locally

```powershell
cd home-dashboard
dotnet test                      # 119 tests, no network needed
dotnet user-secrets --project src/HomeDashboard set "Calendar:Feeds:Outlook:Url" "https://outlook.office365.com/owa/calendar/.../reachcalendar.ics"
dotnet user-secrets --project src/HomeDashboard set "Calendar:Feeds:Google:Url"  "https://calendar.google.com/calendar/ical/.../basic.ics"
.\scripts\run-local.ps1
```

Open <http://127.0.0.1:5124/> (phone layout) and <http://127.0.0.1:5124/?view=tv> (TV layout).
`.\scripts\smoke-test.ps1` prints the status of every tile.

## 2. Install as a Windows service

### On any Windows PC, with one command

Nothing needs to be installed first. Open **PowerShell as administrator** (Start → type *PowerShell* → *Run as
administrator*) and paste:

```powershell
Set-ExecutionPolicy Bypass -Scope Process -Force; irm https://raw.githubusercontent.com/bmsctg/home-dashboard/main/scripts/setup.ps1 | iex
```

[`scripts/setup.ps1`](scripts/setup.ps1) downloads the code and a private copy of the .NET SDK into
`C:\HomeDashboardSetup`, asks for the address used for waste collection dates, and offers to download the Madinah
adhan recordings, set the home network to Private (so the TV can connect), keep the PC awake, and add the dashboard
to your tailnet if Tailscale is installed. Then it installs the service as described below. The first run takes
10–20 minutes on an older PC.

**To update later, run the same command again.** It builds the latest version, keeps the previous one in
`C:\Services\HomeDashboard.previous` and puts it back automatically if the new one does not start. Reminders, the
shopping list and settings are kept.

### From a clone


From an **elevated** PowerShell:

```powershell
.\scripts\install-service.ps1 `
    -OutlookIcsUrl 'https://outlook.office365.com/owa/calendar/.../reachcalendar.ics' `
    -GoogleIcsUrl  'https://calendar.google.com/calendar/ical/.../basic.ics' `
    -TailscaleServe
```

It publishes a self-contained build to `C:\Services\HomeDashboard`, installs the `HomeDashboard` service as
LocalService with automatic restart, stores reminders in `C:\ProgramData\HomeDashboard`, opens port 5124 in the
firewall for the Private profile from the LAN and Tailscale only, and prints the URLs for the laptop and the TV.

Change other settings by editing `C:\Services\HomeDashboard\appsettings.json` and restarting the service
(`Restart-Service HomeDashboard`). Logs: Event Viewer → Windows Logs → Application, source `HomeDashboard`.
Uninstall with `.\scripts\uninstall-service.ps1` (it keeps the reminders).

Give the laptop a DHCP reservation in the router, so the TV's URL stays the same.

## 3. Put it on the TV

1. Install a browser on the TV and find its package name:
   `C:\platform-tools\adb.exe shell pm list packages | Select-String browser`.
2. Update the TV MCP server (copy the new `tv-mcp` build over and restart it, see below), then point it at the
   dashboard from `tv-mcp\scripts` in an elevated PowerShell. This keeps your bearer token, path secret and apps:

   ```powershell
   .\set-dashboard.ps1 -DashboardUrl 'http://<laptop LAN IP>:5124/?view=tv' -BrowserPackage '<package from step 1>'
   ```
3. In the Claude app: "show the dashboard on the TV".

`?view=tv` is the kiosk layout: everything fits one 16:9 screen, larger type, no cursor, no input form. To make the
dashboard the TV's screensaver or start-up page, use a kiosk browser that supports a start URL.

## 4. Use it on the phone

- **At home**: `http://<laptop LAN IP>:5124/`.
- **Away**: with `-TailscaleServe`, the dashboard is at `https://<laptop>.<tailnet>.ts.net:8443/` for devices on your
  tailnet (install Tailscale on the phone). Check with `tailscale serve status`.
- *Add to Home screen* in the phone browser gives it an app icon.

**Never** expose the dashboard with Tailscale *Funnel* or a public tunnel: requests through a local proxy arrive from
127.0.0.1, which the network filter allows, and the dashboard has no login. If you want it public later, put it behind
an authenticating proxy (Cloudflare Access, or OAuth) first.

## Security notes

- Access is limited by client address (loopback, private LANs, Tailscale ranges), and by the firewall rule to the
  Private profile. Anyone on the home Wi-Fi or the tailnet can see the dashboard, change reminders and the shopping
  list, and switch the smart plugs; there are no other write actions.
- Calendar ICS links and the plugs' local keys are secrets. They are kept in the service's registry environment,
  never in `appsettings.json`, and never logged.
- The TV MCP `show_dashboard` tool only opens the configured URL. The model cannot make the TV open any other page.
- The service runs as LocalService and can write only its data folder.

## Guesses to check

| Guess | Where | How to fix |
| --- | --- | --- |
| SL site names `Tungelsta` and `Tungelsta skola` | `Transit:Stops` | The tile lists similar names and ids if one is wrong |
| Home position 59.1027, 18.0465 | `Home` | Set your own coordinates |
| IFIS's default page shows Stockholm's table for the current month, and Stockholm is right for Tungelsta (Haninge is not listed). Not fetched from here because the build machine cannot reach islamiskaforbundet.se | `PrayerTimes:Url`, `IfisPrayerTableParser` | Compare the header with the IFIS page on first run; if the table is not found, the strip shows the last known times and the error |
| SMHI SNOW1gv1 parameter names (`air_temperature`, `symbol_code`, `precipitation_amount_mean`, `wind_speed_of_gust`) and that symbol codes still mean what Wsymb2 1–27 meant | `SmhiForecastParser`, `WeatherSymbols` | Check the tile on first run; a renamed field shows as `–` |
| SL departure `forecast` query parameter (minutes ahead) | `SlTransportClient` | Unknown parameters are ignored by the API, so at worst the default window applies |
| SRV's response shape (`results[].containers[].contentType` and `calendars[].startDate`), taken from a maintained Home Assistant integration that tests a Tungelsta address; not called from here because the build machine cannot reach srvatervinning.se | `SrvWasteScheduleSource` | Check the tile on first run; it says if the address is not found |

## Tests

`dotnet test` runs 133 tests in about two seconds, with no network: fixtures in `tests/HomeDashboard.Tests/TestData`
were captured in the shape of the real APIs for 2026-12-15 07:00 Stockholm time, and a `FakeTimeProvider` pins the
clock. They cover SL mapping and stop lookup, SMHI parsing and daily aggregation, price analysis (VAT, markup,
15-minute averaging, cheapest window, levels), ICS expansion with an Outlook Windows time zone, Google all-day and UTC
events, reminders and shopping list persistence (duplicates, check and uncheck, expiry), waste schedules, solar times against published tables, alert rules, the refresh loop's
stale and not-configured handling, the network filter, and the HTTP API and SignalR hub end to end, including a shopping change pushed to a connected screen.

## Adding a tile

1. Write `MyThingProvider : IWidgetProvider` (key, refresh interval, `FetchAsync` returning a record).
2. Register it in `AddDashboardWidgets`, with a typed client through `AddDashboardHttpClient` if it calls an API.
3. Add a `<article data-widget="my-thing">` to `wwwroot/index.html` and a renderer to `wwwroot/js/dashboard.js`.
