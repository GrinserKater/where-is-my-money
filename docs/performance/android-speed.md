# Speed of the Android app

The measurements of task #34: how fast the Android app is on an old phone and on a fast phone, on a Release build and on a Debug build, what makes it slow, and what to do about it. The measurements were made with a patch that is not part of the app (`measure.patch`, below), so that they can be repeated on another phone and after every change.

**Status:** two phones are measured: the Samsung Galaxy A30s (old, slow) on a Debug build and on a Release build, and the Samsung Galaxy S25 (a fast phone) on a Release build (the Debug build is not measured there: a user gets the Release build). The same steps repeat the measurement later; they are in "How to repeat the measurement".

## What was measured

| | |
|---|---|
| Phones | Samsung Galaxy A30s (SM-A307FN), Android 11 (old, slow); Samsung Galaxy S25 (SM-S937B), Android 17 (fast) |
| App | `master` at the commit `5590314` (after #33) plus `measure.patch` |
| Builds | Release and Debug, both with the id `io.github.grinserkater.whereismymoney.perf` (so that they use the same database) and the debug key of the Android tooling |
| Data | one account "Perf" (CHF) with **20 000 transactions** (4 files of 5000, 20 categories, 30 counterparties, 12 tags, 6 years), made by the small Python script in "How to repeat the measurement" |
| How | the times of all the calls of the agents (name, thread, time the thread was held, total time) and the stalls of the UI thread (a gap of more than 100 ms between two ticks of a timer of 20 ms) are written to the log of the phone with the tag `WIMM-PERF`; the cold start is `adb shell am start -W`; the frames are `dumpsys gfxinfo` |

The size of the package: Release 64.7 MB, Debug 82 MB.

## Results

### Cold start

| | A30s Release, empty database | A30s Release, 20 000 transactions | A30s Debug, 20 000 transactions | S25 Release, 20 000 transactions |
|---|---|---|---|---|
| `am start -W` TotalTime | 6.07–6.12 s | 6.78–7.00 s | not reported by the system | **0.98–1.00 s** |
| The list of accounts is shown after | ≈ 5.9 s | 6.45–6.65 s | 10.6–10.7 s | 0.83–0.85 s |
| From the start of the process to the start of the app (the .NET runtime and Avalonia) | 2.6 s | 2.6 s | 4.5 s | 0.34 s |
| `InitializeDatabase` (migrations and the model of EF Core; not on the UI thread) | 2.75 s | 2.75 s | 3.6 s | 0.35–0.39 s |
| First read of the accounts (UI thread) | 235 ms | 285–291 ms | 509–523 ms | 40–43 ms |
| The sums of the transactions of all the accounts (UI thread) | 148 ms | 0.69–0.91 s | 1.87–1.90 s | 72 ms |

Five runs each; they differ by a few percent. The first start after the installation (the database is made) takes 6.5 s in Release on the A30s and 0.85 s on the S25. The memory after the start is 188 MB on the A30s and 302 MB on the S25.

### The operations (UI thread held; 20 000 transactions)

Every call of an agent runs on the UI thread and holds it for the whole time of the call ("held" equals "total" in the log), so the time of an operation is the sum of its calls.

| Operation | A30s Release | A30s Debug | S25 Release | Calls (A30s Release / A30s Debug / S25) |
|---|---|---|---|---|
| Open the screen of an account (first page of 50) | ≈ 0.4 s | ≈ 0.7 s | ≈ 0.1 s | page 321 / 527 / 89 ms, categories and counterparties 60 / 136 / 11 ms |
| Read the next page (50 rows) | 60–145 ms | 107–150 ms (the first one 300 ms) | 26–58 ms (grows with the depth of the scroll) | |
| Open the form of a transaction (first time) | ≈ 115 ms (+ the view: a stall of 0.86 s) | ≈ 125 ms | ≈ 27 ms | categories, counterparties, tags, currencies |
| Save a new transaction | **1.2 s** (stall 1.4 s) | **3.8 s** (stall 4.4 s) | 0.34 s (stall 0.4 s) | save 504 / 748 / 73 ms, rows 173 / 1422 / 208 ms, **sums 493 / 1591 / 55 ms** |
| Save a changed transaction | 0.73 s (stall 0.9 s) | 3.2 s (stall 3.6 s) | 0.32 s (stall 0.36 s) | save 49 / 87 / 18 ms, rows 133 / 1476 / 250 ms, **sums 551 / 1591 / 55 ms** |
| Archive / unarchive an account | 0.7 s / 0.55 s | not measured | 0.1 s / 0.09 s | save 158 / 9 / 5 ms, **sums 515 / 527 / 93 ms** |
| Delete an account without transactions | 0.77 s | not measured | 0.16 s | description 182 / 53 ms, delete 92 / 24 ms, **sums 490 / 78 ms** |
| Delete an account with 20 000 transactions | ≈ 0.9 s | not measured | ≈ 0.21 s (stall 0.2 s) | delete 722 / 172 ms |

The "rows" after a save are read again for all the rows that were shown on the screen (at least 50): in the Release run a few pages were shown, in the Debug run the user had scrolled 24 pages (about 1250 rows), which is why the reading after a save is so much slower there (1.4 s; a page of 50 rows takes 107–150 ms on Debug and 60–145 ms on Release). The two numbers are therefore not comparable row by row; the sums and the saves are. On the S25 the user had scrolled about 4000 rows (81 pages), so the reading after a save (208–250 ms) is for about 4000 rows.

### Scrolling (`dumpsys gfxinfo`, about 80 frames of scrolling a long list)

| | A30s Release | A30s Debug | S25 Release |
|---|---|---|---|
| Janky frames | 15 of 80 (18.8%) | 12 of 79 (15.2%) | 2 of 228 (0.9%) |
| 50th / 90th / 95th / 99th percentile | 9 / 20 / 38 / 109 ms | 10 / 24 / 53 / 150 ms | 5 / 5 / 5 / 6 ms |
| "Slow UI thread" | 7 | 8 | 2 |

### Import from JSON

| | A30s Release | A30s Debug | S25 Release |
|---|---|---|---|
| Read the file and plan the import (5000 transactions) | 0.85–1.34 s | 2.75–3.93 s | 0.12–0.19 s |
| Store 5000 transactions | **10.9–12.5 s** (2.2 ms each) | **23.8–26.5 s** | **0.77–0.90 s** |
| Put the text of a file of 1.18 MB in the text box | **the UI thread stands for 13.7 s** | | **2.0 s** |
| The same import through the screens (on the UI thread: plan, then store) | not measured | | 0.19 s, then 0.90 s (a stall of 0.94 s) |

The stand of 13.7 s was measured with a marker in the log right at the moment the text reaches the text box (`JsonBox.Text changed to 1182010 chars`, then `UI stall 13723ms`). Before that, with a file of the same size, the screen did not react for about 15 s after the file was chosen and after "Cancel" (the window "the app is not responding" appeared once). The imports of the first test failed because of the time of the test data (a time in the hour that does not exist when the clocks are set forward is refused by the importer, as it should be); the test data were made again without that hour.

## Causes

1. **The database is read and written on the UI thread.** All the agents go to SQLite on the thread that calls them: `Microsoft.Data.Sqlite` does its work synchronously even in its "async" methods. Every operation therefore freezes the screen for the whole time of its calls: 0.5–1.4 s for a save on a 20 000-row database on the old phone (0.3 s on the S25), 11–12 s for a big import on the old phone (0.9 s on the S25), which makes the old phone say that the app does not respond.
2. **The sum of the transactions of all the accounts is worked out again after every change, and it is the largest repeated cost.** It reads the whole table: 0.5 s (Release) to 1.6–1.9 s (Debug) at 20 000 transactions, for every save, every archive, every delete, every return to the list, although one change touches one account.
3. **After a change the screen of an account reads all its rows again** (at least 50, in fact as many as were scrolled), so the cost of a save grows with the depth of the scroll (about 1 ms per row on Debug).
4. **A big text in the text box of the import blocks the UI for seconds** (13.7 s for 1.2 MB on the A30s, 2.0 s on the S25); the file is put into the box, which lays out the whole text on the UI thread. A text of a receipt (a few kilobytes) does not have the problem.
5. **Storing transactions is slow:** 2.2 ms per transaction in Release (5000 in 11 s), with the tracking of changes of EF Core; with the big import on the UI thread this is the second cause of "the app does not respond".
6. **The cold start takes 6–7 s on Release on the A30s** (1.0 s on the S25) and is mostly not the code of the app: 2.6 s from the start of the process to the start of the app (the .NET runtime and Avalonia), 2.75 s of `InitializeDatabase` (the migrations and the model of EF Core are made on every start) and 0.3–0.9 s of the first reads. The Release build does not use the ahead-of-time compilation (`AndroidEnableProfiledAot` is switched off in the project); it has not been measured yet whether it helps.
7. **A Debug build is 1.5–3 times slower than a Release build** in everything above (the runtime is not trimmed and not compiled ahead of time), so the times of a Debug build are not what the user gets.

The causes show on both phones, but on the fast phone every one of them is 5–15 times smaller: no operation of the S25 freezes the screen for more than 0.4 s, and 0.9% of the frames are janky. The slow phone is where the fixes matter, and the amount of data is what makes them matter on any phone.

What is fine: reading a page of the list (60–145 ms), the speed of the scrolling after the page is read (about 19% of the frames are janky, 99th percentile 109 ms on Release), reading the lists of the form (tens of ms), and the memory (188 MB after the start).

The user's impression of the Release build on the A30s: the app reacts quickly; a small delay is felt after every action, and it is tolerable. On the S25 (Android 17) the list of accounts keeps inside the status bar and the navigation bar (checked on a screenshot); the other screens and the keyboard on Android 17 were not looked at in this task.

## What to do

Proposed as separate tasks (nothing of this is done here; each needs the decision of the owner):

1. Move the calls of the database off the UI thread (every agent call that the view models make), and show a progress sign for the operations that take more than about 200 ms. It removes the freezing and the system window "the app is not responding".
2. Work out the sums of the transactions for the account that changed, not for all the accounts, or keep them (and check the indexes of the table of the transactions).
3. After a change, change the row that was changed (or read the first page) instead of reading all the shown rows again.
4. Do not put the text of a big file into the text box of the import: show the name and the size of the file and keep the text in memory; allow the editing only of a short text.
5. Make the storing of a big import faster (no tracking of changes, batches) and do it in the background with a progress sign and a way to cancel.
6. Shorten the cold start: start the database in the background while the window is shown, do not migrate when the database is up to date, and measure the ahead-of-time compilation of the Release build (`RunAOTCompilation`, needs the AOT pack of the Android workload).
7. Measure the same again after the fixes above, on both phones, with this patch.

## How to repeat the measurement

1. From a clean checkout of `master`: `git apply docs/performance/measure.patch`. The patch adds `TimingProxy.cs` (the times of the calls of the agents), `PerfSeed.cs` (the import of test files without the UI), the marks for the text box of the import, and the stall monitor in `App.axaml.cs`.
2. Build the Release and the Debug variant with the same id and label, so that they use the same database (the debug key of the tooling signs both):

   ```bash
   dotnet build src/WhereIsMyMoney.Android/WhereIsMyMoney.Android.csproj -c Release -p:ApplicationId=io.github.grinserkater.whereismymoney.perf "-p:AppLabel=WIMM perf" -p:AndroidSdkDirectory=<sdk> -p:JavaSdkDirectory=<jdk>
   dotnet build src/WhereIsMyMoney.Android/WhereIsMyMoney.Android.csproj -c Debug   -p:ApplicationId=io.github.grinserkater.whereismymoney.perf "-p:AppLabel=WIMM perf" -p:AndroidSdkDirectory=<sdk> -p:JavaSdkDirectory=<jdk>
   ```

   The packages are in `src/WhereIsMyMoney.Android/bin/<Configuration>/net10.0-android/*.perf-Signed.apk`.
3. Test data: four files `perf-data-1.json` … `perf-data-4.json` with 5000 transactions each in the currency of the account "Perf" (CHF), in the format of the import (a JSON array with `Type`, `Timestamp`, `Total`, `TransactionCurrency`, `AccountCurrency`, and optionally `Category`, `Counterparty`, `Description`, `Tags`), every file smaller than 2 MB. Every time must be in a minute that exists in the time zone of the phone (the importer refuses a time in the hour that does not exist when the clocks are set forward), which the script below does by leaving out the hour 02:00–02:59. Put the files on the phone in `/sdcard/Android/data/io.github.grinserkater.whereismymoney.perf/files/seed/`.

   ```python
   import json, random, datetime
   cats = ["Food > Groceries","Food > Bakery","Food > Restaurants","Transport > Train","Transport > Taxi","Transport > Fuel","Home > Rent","Home > Electricity","Home > Internet","Health > Pharmacy","Health > Doctor","Fun > Cinema","Fun > Books","Clothes","Gifts","Education > Courses","Travel > Hotels","Travel > Flights","Bills","Other"]
   shops = [f"Shop {i}" for i in range(1, 31)]
   tags = [f"tag{i}" for i in range(1, 13)]
   words = ["Bread","Milk","Ticket","Coffee","Lunch","Dinner","Book","Fuel","Medicine","Gift","Rent","Phone","Taxi","Snack","Cinema","Shoes"]

   def make(seed, n, start):
       r, used, rows = random.Random(seed), set(), []
       base = datetime.datetime(start, 1, 1, 0, 0)
       while len(rows) < n:
           m = r.randrange(6 * 365 * 24 * 60)
           ts = base + datetime.timedelta(minutes=m)
           if m in used or ts.hour == 2:
               continue
           used.add(m)
           income = r.random() < 0.15
           row = {"Type": "Income" if income else "Expense", "Timestamp": ts.strftime("%Y-%m-%d %H:%M"),
                  "Total": round(r.uniform(1, 3000 if income else 400), 2), "TransactionCurrency": "CHF", "AccountCurrency": "CHF",
                  "Counterparty": r.choice(shops), "Description": f"{r.choice(words)} {r.randrange(1000)}"}
           if r.random() < 0.8: row["Category"] = r.choice(cats)
           if r.random() < 0.3: row["Tags"] = r.sample(tags, r.randrange(1, 4))
           rows.append(row)
       return rows

   for i in range(4):
       with open(f"perf-data-{i + 1}.json", "w") as f:
           json.dump(make(1000 + i, 5000, 2020), f, ensure_ascii=False, indent=1)
   ```
4. Install the app with `adb install -r --user 0` (without `--user 0` a phone with the "Dual Messenger" profile of Samsung gets a second copy of the app with its own data) and start it: the patch makes the account "Perf" (CHF) and imports the files by itself (about 1 minute on the A30s Release, 2 minutes on its Debug, 5 seconds on the S25; the log line `SEED finished`) and renames them to `*.done`.
5. Cold start: `adb shell am force-stop <id>` then `adb shell am start -W -n <id>/<activity>`, five times; the log is read with `adb logcat -d -s WIMM-PERF` (`adb logcat -c` clears it before a run).
6. The operations: reset the counters with `adb shell dumpsys gfxinfo <id> reset`, then do by hand, with a pause of 5 seconds: open the account, scroll the list, add a transaction, change the first one, archive and unarchive an account, delete an account; read the log and `dumpsys gfxinfo <id>`.
7. Remove the patch (`git apply -R`), uninstall the app with the id `…perf` from the phone.
