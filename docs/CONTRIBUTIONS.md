# Contribution summary (DRAFT: each member must check and complete their own row)

Generated from the Git history of `main` on 7 Dec 2026. Commit counts exclude merge commits. PR = pull request on GitHub (`irerajochebed/Repair_Connect_DotNet`).

| Member | Role in the plan | Evidence in Git | Main work |
| --- | --- | --- | --- |
| Irera Mukawera Jockebed (27453) | Backend lead: solution, database, Identity, admin | 6 commits; PRs #2, #7, #12, #13, #17 | Project structure; admin backend, entities, Identity and first migration (`0688f49`); admin notifications for technician applications (`7e209b8`); move to ASP.NET Core Web API + React/Vite (`67ef822`); authentication and login flow fix (`e709710`); local-time timestamps (`88480c1`) |
| Byiringiro Octave (27493) | Frontend lead: layout, account, technician and admin pages | 17 commits; PRs #1, #3, #6, #8, #9, #10, #11, #14, #15, #18, #19, #20, #21 | Repair request flow, comparing applicants and booking (`5631b86`, `d3d850d`); admin roles and access (`23dd84b`); CI/CD and Docker deployment (`3a1fca2`, `43a3c8b`, `09105c5`); authenticator-app 2FA (`c3013d6`); audit log of admin actions (`b282d8f`); documentation and deliverables (`ea0986b`) |
| Bizimana Olivier (27582) | Frontend: public and client pages | 4 commits (26 Nov), PR #4 | New UI with services, models and controllers (`33b1400` … `68ee6f0`) |
| Hirwa Michael (27442) | Backend: technician flow, documents, categories | Branch `27442_Hirwa_Michael` (no commits in `main` yet) | *To be completed by Hirwa* |
| Igitangaza Eddy (22838) | Backend: technician browsing, client flow, reviews, tests | Branch `22838_Igitangaza_Eddy`: `b96605a` / PR #5 (26 Nov: technician directory, request/booking and review services, 23 tests; closed when `main` was rebuilt). Exam-hardening PR from `22838_Igitangaza_Eddy_exam` (this change). | Performance work: k6 load test, synthetic demo data, technician-listing optimisation with an equivalence test, frontend code splitting (`docs/PERFORMANCE.md`). Abuse protection: rate limit on sign-in, 2FA and register, with tests. Sign-out clears browser session data. CI workflow that builds and runs all tests on every push/PR. Security risk→control map, example requests for the main workflow, this summary. |

**Shared work:** the work plan and task split (22 Nov), merging and conflict resolution (Octave, Irera), and reviewing each other's PRs. *Add reviewers' names to each PR before submission. Right now most PRs were merged without a recorded review.*

**For the defence**, each member should be able to point at their commits (`git log --author="<name>"`) and explain one design decision and one check they used to validate it.
