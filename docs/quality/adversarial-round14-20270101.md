# Adversarial round 14, 2027-01-01

Issue #207. The tests are in `Regression/Round14` of the unit and integration projects and run on every backend pull request with the other rounds (`.github/workflows/qualification.yml`, job `rounds`). They were committed and run on GitHub before any fix; the issue has the links of the runs before and after.

## Proven and fixed

| # | Severity | What was wrong | Root cause | Fix |
|---|---|---|---|---|
| 1 to 4 | Critical | A phone number was given for a trip that had ended or changed captain, to staff who had lost the right, to a session that had ended, or under an expiry already past | `TripContactService` read the time, trip, person and number before the trip lock, and nothing held the rights until the commit | Everything is read under the lock; account, session and staff rights are shared until the commit |
| 8 | High | A zone with trips moved to another city and showed them to its staff | The move was not part of the guard | Refused once the zone has a trip, at the proposal and at the approval |
| 9 | High | A zone closed or changed shape while a captain stood at the pickup | `Arrived` was missing from the trips that have not started | Added |
| 10 to 12 | High | Prices copied from a closed zone, a proposal accepted that could never be approved, a new zone without some services of its city | The proposal asked for any price and the copy took one zone, open or not | One source of current prices for both, open zones first, missing services added |
| 13 | Medium | Zone, price, service and setting proposals were listed before they were made when the clock went back | Only the expiry was compared | The creation is compared too |
| 14 | Low | An all-zero cursor was accepted as the first page | Only the form was checked | Refused with 400 |
| 15 | High | A repeated request gave its stored answer to staff who no longer reached the resource (14 commands); `decideWithdrawal` failed with 500 | The stored answer was returned before the command's own check | The check runs before the stored answer too |
| 16, 19 | High | Stored answers never expired and were never cleaned | `ExpiresAt` was written and never read | Answers end after thirty days and are erased hourly in steps; keys stay |
| 18 | Medium | A lifetime that is empty once stored was accepted | Compared before rounding to microseconds | Compared as stored |
| 20, 21 | High | Money of a later moment or of tomorrow counted today | No upper bound | Bounded by this moment |
| 22 | High | One summary mixed two moments | Separate queries without a snapshot | One repeatable-read snapshot |
| 23 | Medium | A link answered differently before and after it was stored | The unrounded times were kept | Held as stored |
| 24 | Medium | With equal times or after a clock went back, a new link was revoked instead of the oldest | Ordered by time | Ordered by a database sequence |
| 25 | Medium | A proposal could expire as it was stored, and an older one replaced a newer | No comparison as stored or with the waiting one | Both |
| 26 | Medium | Text and JSON that PostgreSQL cannot hold passed the domain | Not checked | Refused before anything changes |
| New | Medium | On a busy server genuine text, a phone number for example, could fail its pattern check with an error | The check was cut off after 100 ms of wall-clock time | Patterns are matched in time that grows with the text only, without a clock |
| New | High | Stored answers of staff kept the name and number of an erased person | Only the person's own answers were deleted | Answers that name the person are erased too |

## Not proven

These tests passed before any fix and stay as a guard.

- 5: a captain who was released never gets the same trip again, so an old link cannot return.
- 6: a person on a running trip cannot be suspended, and a link of an ended trip shows only that it ended.
- 7: a share, a revoke or an open link during a reassignment shows nothing of the captain who left.
- 17: under a clock that went back, a repeat gets its stored answer and has no second effect.
- 24, limit: simultaneous requests never leave more than five links.
- 14, rest: unknown, foreign and expired cursors neither repeat, skip nor show another city.
