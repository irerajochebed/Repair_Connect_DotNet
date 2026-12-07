# Performance: baseline, bottleneck, optimisation, comparison

This covers the rubric items *Baseline and workload*, *Optimization*, *Comparison and analysis* and *Frontend performance*.

## 1. Workload

| Item | Value |
| --- | --- |
| Endpoint | `GET /api/technicians/available`. This is the list a client sees when choosing a technician, the first step of the main workflow. It is public, so it gets the most traffic. |
| Request mix | 50% no filter, 30% one category, 20% category + date + time (see `loadtests/technicians-available.js`) |
| Concurrency | 20 virtual users, constant, with 0.2 s think time between requests |
| Duration | 10 s warm-up (not counted), then 60 s measured |
| Dataset | Synthetic demo data: 200 approved technicians, 50 clients, 20 completed jobs with reviews per technician (4,000 bookings and reviews), plus about 70 open bookings |
| Pass criteria (k6 thresholds) | p95 < 1000 ms and error rate < 1% |
| Tool | [k6](https://k6.io) (`winget install k6 --source winget`) |

Record the environment with each run: laptop model, CPU, RAM, OS, SQL Server edition, and `Release` build. The script writes date, target, users, duration, requests, RPS, p50/p95/p99 and error rate to `docs/performance/results/<label>.txt` and the full k6 output to `<label>.json`.

## 2. How to reproduce

1. **Create the synthetic data.** Run this once, in the repo root, with SQL Server running:

   ```powershell
   dotnet user-secrets set "DemoData:Enabled" "true"
   dotnet user-secrets set "DemoData:Password" "<choose a demo password>"
   # optional sizes: DemoData:Technicians (200), DemoData:Clients (50), DemoData:CompletedJobsPerTechnician (20)
   dotnet ef database update
   dotnet run --launch-profile http     # seeds once on start-up, then stop it with Ctrl+C
   ```

   Demo accounts are `client1..client50@demo.repairconnect.test` and `technician1..technician200@demo.repairconnect.test`. They all use the password you set. It lives only in User Secrets, outside Git.

2. **Run before and after with identical settings:**

   ```powershell
   .\loadtests\run-before-after.ps1          # optional: -Vus 50 -Duration 120s
   ```

   The script starts the API in `Release` mode twice against the same database. The first run uses `Performance:OptimizedTechnicianQuery=false` (the original code). The second uses `true` (the optimised code). It runs the warm-up and the measured k6 run each time, then saves `baseline.txt` and `optimized.txt`.

   To run a single test by hand: `k6 run -e BASE_URL=http://localhost:5202 -e LABEL=manual loadtests/technicians-available.js`

## 3. Bottleneck (evidence from the code and the SQL)

The original listing (`LoadCandidatesOriginalAsync` in `Controllers/TechniciansController.cs`) did this:

```csharp
db.TechnicianProfiles
  .Include(tp => tp.User)
  .Include(tp => tp.Categories).ThenInclude(tc => tc.Category)
  .Include(tp => tp.Bookings).ThenInclude(b => b.RepairRequest)   // ALL bookings, ever
  .Include(tp => tp.Bookings).ThenInclude(b => b.Review)
  .ToListAsync();                                                  // then filter in memory
```

* EF Core turns this into **one SQL query that joins two collections**: categories × bookings. Each technician comes back as (categories × bookings) rows. With 3 categories and 20 bookings that is 60 rows per technician, about 12,000 rows per request for 200 technicians. This is the "cartesian explosion" problem.
* It loads **every past booking, its repair request and its review** only to (a) count reviews and (b) check the few *open* bookings for time-slot conflicts.
* The **category filter runs in C# after everything is loaded**. A filtered request costs as much as an unfiltered one.
* So the cost grows with the **whole booking history**, and it gets slower every week the system is used.

You can see this yourself: set `"Microsoft.EntityFrameworkCore.Database.Command": "Information"` under `Logging:LogLevel` in `appsettings.Development.json`, call the endpoint, and look at the SQL and its duration in the console.

## 4. Optimisation (`LoadCandidatesOptimizedAsync`)

1. **Category filter in SQL**: `WHERE EXISTS (... CategoryId IN (...))`. Technicians who don't match are never loaded.
2. **Filtered include**: only `Pending`, `Accepted` and `InProgress` bookings are loaded. These are the only ones the availability check uses.
3. **`AsSplitQuery()`**: separate small queries replace one multiplied join.
4. **Ratings computed by the database**: `GROUP BY TechnicianId` with `COUNT` and `SUM`, instead of loading every review.
5. **Fixed order** (`ORDER BY UserId`), so ties in the final sort give repeatable results.

**Behaviour and access control still hold.** The test `TechnicianListingPerformanceTests.OptimizedListing_ReturnsSameResultsAsOriginal` runs both versions on the same synthetic data and checks that the JSON is byte-for-byte identical for five different filter combinations. The other tests check that unapproved technicians stay hidden, that ratings are correct, and that the existing workflow and authorization tests still pass. The endpoint stays anonymous and read-only, as before.

## 5. Results: API

Both runs were on 7 Dec 2026, 60 s each, on the same machine and data. Raw files are in `docs/performance/results/` (`baseline.txt`/`.json`, `optimized.txt`/`.json`).

| Metric | Baseline (original) | Optimised | Change |
| --- | --- | --- | --- |
| Requests (60 s) | 303 | 5,159 | 17x more |
| Requests/second | 4.8 | 85.7 | 17.9x higher |
| p50 latency (ms) | 3,852.4 | 25.5 | 99.3% lower |
| p95 latency (ms) | 8,392.3 | 60.8 | 99.3% lower (138x faster) |
| p99 latency (ms) | 8,868.4 | 87.2 | 99.0% lower |
| Error rate | 0.00% | 0.00% | no change |
| k6 threshold p95 < 1000 ms | failed | passed | |

Environment: Lenovo IdeaPad Slim 5 (Intel i7-13620H, 16 GB RAM), Windows 11, SQL Server 2025 Express (localhost\SQLEXPRESS), API in Release, k6 2.4.0 on the same laptop. Dataset as in section 1: 200 technicians, 4,000 completed and reviewed jobs.

**What the numbers mean.** With the original query, 20 users waited about 4 s for half the requests and over 8 s for the slowest 5%. The API could serve fewer than 5 requests a second, because every request pulled the full history of 4,000+ bookings with reviews through a multiplied join. After the change, each request reads only open bookings and gets ratings by `GROUP BY`. The slowest 5% now finish in 61 ms, and throughput is about 18 times higher with no errors.

**How to read p95 and RPS.** p95 is the time 95% of requests finish within, so it shows what slow users experience. RPS shows how much load the API handles. Both runs use the same machine, data, request mix, users and duration, so the difference comes from the code change.

**Limitations and trade-offs**
* This is one laptop running the API, SQL Server and k6 together, so they compete for CPU. Absolute numbers are lower than on a server. The before/after comparison is still fair.
* The optimised version makes 4 to 5 small round trips instead of 1 big one. With a tiny dataset the original may be equally fast. The gain grows with booking history (try `DemoData:CompletedJobsPerTechnician` = 50).
* SQL Express limits memory and CPU. Results at higher concurrency would change on a full SQL Server.
* The response still returns every matching technician. Next steps would be paging, and an index on `Bookings(TechnicianId, Status)` (filtered by `Status`), both measured the same way.

## 6. Frontend performance (browser)

**Baseline.** The whole React app shipped as **one JavaScript file**, even on the home page. That included the admin workspace, repair workspace and 2FA/QR-code pages a visitor never opens. Measured with `npm run build`, same machine, same dependencies:

| Initial JavaScript for the home page | Size | Gzipped |
| --- | --- | --- |
| Before (single bundle) | 381.02 kB | 112.27 kB |
| After (route-based code splitting) | 280.48 kB | 88.93 kB |
| **Change** | **-26%** | **-21%** |

Raw build output: `docs/performance/results/frontend-build-before.txt` and `frontend-build-after.txt`.

**Change.** `frontend/src/App.jsx` now loads Explore, Account, Dashboard and Security with `React.lazy`. Each page downloads the first time it's opened: Dashboard is 62.8 kB, Security 22.3 kB, Explore 9.0 kB, Account 9.0 kB.

**Browser check (Chrome DevTools).** Run `npm run build` and `npm run preview`, open the site in an Incognito window, then go to DevTools → **Lighthouse** → *Performance*, *Mobile*, and click Analyze. Record First Contentful Paint, Largest Contentful Paint and Total Blocking Time before (`git stash` the App.jsx change) and after. The **Network** tab with "Slow 4G" throttling shows the smaller first download.

**Trade-off.** The first visit to each other page makes one extra small request, shown as a "Loading…" spinner. Bootstrap CSS (282 kB, 41 kB gzipped) is still loaded whole. Trimming it is a possible next step.
