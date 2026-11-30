# APC Tracker

I built APC Tracker to collect vehicle occupancy observations from a GTFS-Realtime vehicle-position feed and keep a local history for review. A live feed shows the current state, but I wanted to trace what a vehicle reported at a particular stop and point in its trip across several collection days.

The application runs from PowerShell on a Windows workstation and opens a local dashboard in Chrome. Feed requests come from that workstation, so it can be used with endpoints that are reachable only from the city network.

## What it does

- Read binary protobuf, protobuf text, or GTFS-Realtime JSON vehicle-position feeds.
- Save occupancy alongside the vehicle, route, trip, stop ID, stop sequence, and progress status.
- Keep the vehicle timestamp, feed timestamp, collection time, position, and other available fields.
- Show live vehicles and filter saved history by UTC collection date and exact vehicle, route, trip, or stop IDs.
- Export all matching saved observations as CSV.
- Deduplicate repeated source observations while preserving changed values and new vehicle timestamps.
- Retain history in a local SQLite database between runs.
- Save compressed original responses for later inspection, unless disabled for a run.

## Main areas

- **Live vehicles:** Inspect the latest successful feed state, occupancy coverage, source times, stop sequence, and trip progress.
- **Saved history:** Review observations first collected on a selected UTC date, with filters and paginated results.
- **Collection notes:** Check the latest request status, feed age, storage location, and available history dates.

The occupancy menu follows seven categories: Empty, Many seats available, Few seats available, Standing room only, Crushed standing room only, Full, and Not accepting passengers. Missing or other feed values display as a dash. Original values remain in the saved records and CSV exports.

## Running locally

Use Windows 10 or 11 with Windows PowerShell 5.1 or PowerShell 7 and Google Chrome. No separate Python installation, protobuf package, or database service is needed. The launcher compiles the bundled C# source and uses Windows' built-in SQLite library.

1. Download or clone the repository and keep its application files together in a writable local folder.
2. Connect the workstation to the network that can reach the feed.
3. Run `Start-APC.cmd` and paste the complete vehicle-position feed URL when prompted.
4. Keep PowerShell open and the PC awake while collecting. Press **Ctrl+C** in PowerShell to stop.

The URL and polling interval are saved in `data/settings.json`. Subsequent starts reuse them. The default interval is 30 seconds after each completed request. Closing Chrome leaves collection running.

To change the saved interval from PowerShell:

```powershell
.\Start-APC.ps1 -IntervalSeconds 15
```

For installation details, optional switches, backups, and troubleshooting, see [READ-ME-FIRST.txt](READ-ME-FIRST.txt). Organization policies may require IT approval to run PowerShell scripts or compile the bundled source.

## Saved data

History is stored in `data/apc-history.sqlite`; compressed feed responses are stored under `data/raw`. Keep the same data folder when restarting or updating the application. Stop the collector before backing up the entire data folder.

The history date filter uses the UTC date when a unique observation was first collected. Dashboard timestamps use the browser's local timezone, and CSV timestamps use UTC. A repeated observation first saved yesterday remains under yesterday's collection date.

Settings, databases, responses, exports, and logs are excluded from version control. A feed URL can contain an access token, so keep the local settings file private. The dashboard listens on the workstation's loopback address and uses a new random access path each run.

## Review limits

Occupancy is a category rather than an exact passenger count. The tracker does not derive boarding, alighting, or onboard counts from it. A missing occupancy field is never treated as Empty.

“Stopped at” refers to the reported stop. “Approaching” and “Travelling toward” refer to an upcoming stop. Stop names, total stops, completion percentages, and schedule comparisons require additional static GTFS information.

Collection pauses when the script stops, the PC sleeps, or the feed is unreachable. Missed observations cannot be recovered from a current-state feed. During a request failure, the dashboard keeps the last successful state visible and displays a warning. Monitor disk space because saved history and raw responses are not automatically deleted.

## Checking the installation

Run the offline preflight from the application folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Test-APC.ps1
```

The preflight uses synthetic vehicle records to check input formats, SQLite storage, duplicate handling, history filters, CSV export, and persistence. It does not contact a real feed or change your saved history. Actual feed access must be checked on the collection workstation.

## Author

Omar Khattab — [GitHub](https://github.com/Omar-Khattab-01)
