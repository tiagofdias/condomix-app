# Condomix

Condominium management for small administration companies and their owners. The app is in Portuguese (pt-PT) and in English.

- **Administration**: buildings, units, owners, budgets, quotas, payments, receipts, bank statements, suppliers and invoices, debts with the legal deadline, and yearly accounts.
- **Selling a unit**: the declaration of charges and debts that the law gives 10 days to issue. Owners can ask for it in their account.
- **Fire insurance**: policies for the building, the common parts or one unit, with what is missing and what is about to end.
- **Works**: quotes side by side, and the three that the law asks for before big works.
- **Documents**: the building's archive, with a choice of what owners can see. Up to 10 MB a file.
- **Late payments**: legal interest, penalties approved by the owners, and court processes with the notice owners must get every six months.
- **Upkeep**: problems that owners report with a photo, regular maintenance with its next date, and announcements to the building.
- **Accounting**: journal, account statements, trial balance, closing a year, and the annual report for the assembly.
- **Meetings**: notice with proxy form and legal deadlines, attendance, votes by permilage with the majority each point needs, minutes ready to sign, and answers from absent owners.
- **Owners**: what they owe, how to pay, their receipts and the building's accounts.
- **Sign-in**: password or passkey.
- **Android app**: the same accounts on the phone, for owners and for staff at the building.

It is free to use and runs on free plans.

![The fees of a building: each month of each unit is a tile, paid, partly paid or overdue](demo/screenshots/website/02-fees.png)

Try it at [condomix-demo.vercel.app](https://condomix-demo.vercel.app). The [demo folder](demo) has a video and screenshots of the website and the Android app.

## Run it

With Docker: `docker compose up --build`, then open http://localhost:8080.

Without Docker you need .NET 10, Node 22 and PostgreSQL 16 or later, with a `condomix` role (password `condomix`, allowed to create roles and databases) and a `condomix` database.

```sh
cd web && npm ci && npm run build && cd ..
dotnet run --project src/Condomix.Api -- migrate sample   # creates the tables and the invented data
dotnet run --project src/Condomix.Api                     # http://localhost:5080
```

The sample accounts are `admin@exemplo.pt` and `condomino@exemplo.pt`, both with the password `condomix-exemplo`. Add `en` after `sample` for invented data in English. Never load the sample data on a public address.

While working on the pages, run `npm run dev` in `web/` next to the API.

## Email

Without it, invites and password links appear on the screen and the staff send them. To turn it on, create a free [Brevo](https://www.brevo.com) account (300 emails a day), confirm a sender address and create an API key. With Docker, put them in a file called `.env` next to `docker-compose.yml`, which git ignores:

```sh
EMAIL_KEY=...
EMAIL_FROM=condominios@example.pt
```

On Render, fill in `Email__Key` and `Email__From`. Each company can send 100 emails a day, because anyone can register one. Links in emails start with `APP_URL`, or with the address Render gives.

An administrator who forgot the password and has nobody else to ask can get a link with `docker compose exec app dotnet Condomix.Api.dll password-link admin@exemplo.pt`.

## Backups

With Docker, the folder `copias` gets one copy of the database a day and keeps the last 14. They have everybody's data and password hashes, so keep the folder private, and copy it to another disk: a copy on the same computer is lost with it.

```sh
docker compose exec backup sh /backup.sh save     # a copy now
docker compose stop app                           # to put a copy back
docker compose run --rm backup sh /backup.sh restore condomix-2026-12-27.dump
docker compose start app
```

Restoring first saves the current data as `antes-de-repor-….dump`. It also works on a new computer: put the copies in `copias` first. Data erased after a copy was made comes back with it, so erase it again.

## Test it

```sh
dotnet test                          # rules, API and data separation, on a temporary database
cd web && npm run e2e                # the whole journey in a browser
```

## How it is built

One .NET API serves the React app from the same address, with one PostgreSQL database.

| Folder | What is there |
| --- | --- |
| `src/Condomix.Domain` | Pure rules: splitting money, quotas, payment order, tax number, IBAN, statement files |
| `src/Condomix.Api` | `Auth`, `Buildings`, `Finance`, and `Data` with the tables and migrations |
| `web` | The React app |
| `tests` | Tests |

Rules to keep:

- **Companies never mix.** Each record has a `CompanyId`. The app filters by it, and PostgreSQL checks it again with row-level security. A new table needs its own rules in its migration; a test fails without them. The database address has to be direct, never a transaction pooler.
- **Money records are only added.** Corrections are opposite records. The app's database role cannot change or delete them.
- **Two languages, Portuguese first.** Pages write their text as `` t`Texto em português` `` and `web/src/english.ts` holds the English, which the build checks. The server picks between both with `Language.Say`. What goes into the records, and the meeting notice sent by email, is always in Portuguese.
- **The books are worked out, not stored.** `Accounting.Journal` builds them from quotas, payments, invoices and manual entries, so they cannot disagree with the rest of the app. The account numbers follow the Portuguese SNC, which has no official plan for condominiums: ask an accountant to confirm them.
- **Personal data can be copied and erased.** A new table that points to a person has to be added to `PrivacyEndpoints`, in the copy and in the check for records to keep. Update the privacy page when the app starts to use data in a new way.
- **Notices by email need proof.** The law only allows them for owners who asked for it in an earlier meeting, and each owner has to confirm. The staff choose who, and `NoticeDelivery` keeps both dates.
- **Meeting rules live in `Meetings`.** They follow articles 1422, 1425, 1430 and 1432 of the Civil Code. Staff choose the majority of each point.
- **The social support index changes every year.** Add the new amount to `DebtRules` when it is published.
- **Amounts always add up.** `Money.Split` gives the spare cents to the largest remainders.
- **A debt belongs to a person and a unit.** It stays with whoever owned the unit when the period began.

## Android app

`mobile/` is a native app made with React Native and Expo.

- **Owners**: what they owe and how to pay, receipts, the building's accounts, meetings, documents, and issues with a photo.
- **Staff at the building**: issues, maintenance and announcements. Office work opens as in the browser.
- **On the phone**: notices of what is new, a fingerprint lock, the last pages without a connection, and issues that wait on the phone until there is one.

The app looks for news every few hours by itself, so there is no account at Google and no cost. It starts connected to the public demo: a company's owners change the address on the first page. The server must use `https`. Passkeys work only in the browser.

It shares the types, texts and translations of `web/src`. Receipts, notices, minutes and declarations are the pages of the web app, so the legal words exist once. `npm run check` in `mobile/` checks types and texts, and `mobile/build-apk.sh` makes the file to install.

## Show it as a public demo

Set `Demo=true` and visitors can try the app without an account. Each one gets a separate company with the sample data and can switch between the management and an owner. The first visit of each day erases everything from the day before, so it refuses to start on a database that already has accounts.

It runs on [Vercel](https://vercel.com) from the `Dockerfile`: import the repository with the **Container** preset, add a Neon database from **Storage**, and set `PORT=8080`, `TrustProxy=true`, `MigrateOnStart=true` and `Demo=true`. Vercel's free plan is for non-commercial use.

## Put it online for free

1. Create a project on [Neon](https://neon.com) in Frankfurt and copy the **.NET** connection string with connection pooling turned **off**.
2. On [Render](https://render.com), create a Blueprint from this repository. Fill in the connection string and the address (`Passkeys__Domain`, for example `condomix.onrender.com`).
3. In the GitHub repository settings, add the variable `APP_URL` (`https://…`) and the secret `JOB_KEY`, with the value Render created for `Jobs__Key`. GitHub then issues the monthly quotas.

The free host sleeps after 15 minutes without visits, so the first visit takes up to a minute. Neon's free plan can only go back 6 hours, and the daily copy above only runs with Docker, so set up a backup before using real data.
