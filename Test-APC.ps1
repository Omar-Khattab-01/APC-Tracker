#requires -Version 5.1
# Offline preflight using synthetic vehicle records only.
$ErrorActionPreference = 'Stop'
$testFolder = Join-Path ([IO.Path]::GetTempPath()) ('CityAPC-Test-' + [Guid]::NewGuid().ToString('N'))
function Check($condition, [string]$message) {
    if (-not $condition) { throw ('FAILED: ' + $message) }
    Write-Host ('PASS: ' + $message) -ForegroundColor Cyan
}
try {
    if (-not ('CityApc.Feed' -as [type])) {
        if ($PSVersionTable.PSEdition -eq 'Desktop') {
            Add-Type -Path (Join-Path $PSScriptRoot 'ApcCore.cs') -ReferencedAssemblies @('System.dll','System.Core.dll','System.IO.Compression.dll','System.Net.Http.dll')
        } else { Add-Type -Path (Join-Path $PSScriptRoot 'ApcCore.cs') }
    }
    $sample = @'
header {
  gtfs_realtime_version: "2.0"
  incrementality: FULL_DATASET
  timestamp: 946684800
}
entity {
  id: "fixture-1"
  vehicle {
    trip {
      trip_id: "demo-trip-1"
      start_time: "00:00:00"
      start_date: "20000101"
      schedule_relationship: SCHEDULED
      route_id: "demo-route"
    }
    position {
      latitude: 0.0
      longitude: 0.0
      bearing: 0.0
      speed: 0.0
    }
    current_stop_sequence: 1
    current_status: STOPPED_AT
    timestamp: 946684791
    stop_id: "demo-stop-1"
    vehicle {
      id: "demo-vehicle-1"
    }
    occupancy_status: FEW_SEATS_AVAILABLE
  }
}
entity {
  id: "fixture-2"
  vehicle {
    trip {
      trip_id: "demo-trip-2"
      start_time: "00:00:00"
      start_date: "20000101"
      schedule_relationship: SCHEDULED
      route_id: "demo-route"
    }
    position {
      latitude: 0.01
      longitude: 0.02
      bearing: 0.0
      speed: 0.0
    }
    current_stop_sequence: 2
    current_status: STOPPED_AT
    timestamp: 946684792
    stop_id: "demo-stop-2"
    vehicle {
      id: "demo-vehicle-2"
    }
  }
}
'@
    $json = @'
{
  "header": {
    "gtfsRealtimeVersion": "2.0",
    "incrementality": "FULL_DATASET",
    "timestamp": "946684800"
  },
  "entity": [
    {
      "id": "fixture-1",
      "vehicle": {
        "trip": {
          "tripId": "demo-trip-1",
          "startTime": "00:00:00",
          "startDate": "20000101",
          "scheduleRelationship": "SCHEDULED",
          "routeId": "demo-route"
        },
        "position": {
          "latitude": 0.0,
          "longitude": 0.0,
          "bearing": 0.0,
          "speed": 0.0
        },
        "currentStopSequence": 1,
        "currentStatus": "STOPPED_AT",
        "timestamp": "946684791",
        "stopId": "demo-stop-1",
        "vehicle": {
          "id": "demo-vehicle-1"
        },
        "occupancyStatus": "FEW_SEATS_AVAILABLE"
      }
    },
    {
      "id": "fixture-2",
      "vehicle": {
        "trip": {
          "tripId": "demo-trip-2",
          "startTime": "00:00:00",
          "startDate": "20000101",
          "scheduleRelationship": "SCHEDULED",
          "routeId": "demo-route"
        },
        "position": {
          "latitude": 0.01,
          "longitude": 0.02,
          "bearing": 0.0,
          "speed": 0.0
        },
        "currentStopSequence": 2,
        "currentStatus": "STOPPED_AT",
        "timestamp": "946684792",
        "stopId": "demo-stop-2",
        "vehicle": {
          "id": "demo-vehicle-2"
        }
      }
    }
  ]
}
'@
    $textFeed = [CityApc.Feed]::Decode([Text.Encoding]::UTF8.GetBytes($sample))
    $binaryFeed = [CityApc.Feed]::Decode([Convert]::FromBase64String('Cg0KAzIuMBAAGICHtcMDEn8KCWZpeHR1cmUtMSJyCi8KC2RlbW8tdHJpcC0xEggwMDowMDowMBoIMjAwMDAxMDEgACoKZGVtby1yb3V0ZRIUDQAAAAAVAAAAAB0AAAAALQAAAAAYASABKPeGtcMDOgtkZW1vLXN0b3AtMUIQCg5kZW1vLXZlaGljbGUtMUgCEn0KCWZpeHR1cmUtMiJwCi8KC2RlbW8tdHJpcC0yEggwMDowMDowMBoIMjAwMDAxMDEgACoKZGVtby1yb3V0ZRIUDQrXIzwVCtejPB0AAAAALQAAAAAYAiABKPiGtcMDOgtkZW1vLXN0b3AtMkIQCg5kZW1vLXZlaGljbGUtMg=='))
    $jsonFeed = [CityApc.Feed]::Decode([Text.Encoding]::UTF8.GetBytes($json))
    Check ($textFeed.Rows.Count -eq 2 -and $binaryFeed.Rows.Count -eq 2 -and $jsonFeed.Rows.Count -eq 2) 'Text, binary protobuf, and JSON decode'
    Check ($textFeed.Rows[0]['vehicle_id'] -eq 'demo-vehicle-1' -and $textFeed.Rows[0]['stop_id'] -eq 'demo-stop-1') 'Vehicle and stop IDs'
    Check ($textFeed.Rows[1]['occupancy_status'] -eq $null) 'Missing occupancy stays missing'
    [IO.Directory]::CreateDirectory($testFolder) | Out-Null
    $dbPath = Join-Path $testFolder 'test.sqlite'
    [CityApc.Db]::Init($dbPath)
    $db = New-Object CityApc.Db -ArgumentList $dbPath
    try {
        Check ($db.Save($textFeed,'2000-01-01T00:00:00.000Z',$null) -eq 2) 'SQLite storage available'
        Check ($db.Save($binaryFeed,'2000-01-01T00:01:00.000Z',$null) -eq 0) 'Binary equivalent deduplicates'
        Check ($db.Save($jsonFeed,'2000-01-01T00:02:00.000Z',$null) -eq 0) 'JSON equivalent deduplicates'
        $filters = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        $filters['date'] = '2000-01-01'
        $filters['vehicle_id'] = 'demo-vehicle-1'
        $result = $db.History($filters)
        Check ($result['total'] -eq 1) 'History filtering'
        $writer = New-Object IO.StringWriter
        $db.Export($filters,$writer)
        $rows = @($writer.ToString() | ConvertFrom-Csv)
        Check ($rows.Count -eq 1 -and $rows[0].occupancy_status -eq 'FEW_SEATS_AVAILABLE') 'CSV export'
    } finally { $db.Dispose() }
    $db = New-Object CityApc.Db -ArgumentList $dbPath
    try { Check ($db.Count() -eq 2) 'History survives reopening' } finally { $db.Dispose() }
    Write-Host 'Offline checks passed. City feed access must be checked on the city network.'
} finally {
    if (Test-Path -LiteralPath $testFolder) { Remove-Item -LiteralPath $testFolder -Recurse -Force }
}
