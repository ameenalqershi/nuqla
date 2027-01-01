# API qualification

Issue #204 closes what the adversarial rounds left undecided. Its last comment lists every point with the GitHub run that proves it.

## What runs on every backend pull request

`.github/workflows/qualification.yml` has four jobs on real PostgreSQL. A job fails when an operation of `openapi.v1.json` is not observed or when a result settles nothing, so a gap cannot return quietly.

| Job | What it proves |
|---|---|
| `rounds` | The original tests of every adversarial round pass on the newest code. |
| `matrix` | The real program refuses missing and invalid headers, wrong bodies, each wrong field alone, malformed identifiers and out-of-range pages for their own reason, and changes no business table. Sessions that are missing, forged, expired, revoked, or of a suspended or leaving account answer 401; a wrong role or a missing grant answers 403. |
| `paired` | A broken copy of a genuine request is refused for what is broken in it, and the genuine request still gets its answer. |
| `wire` | Every answer of every journey fits the contract. A refusal by a stand-in for sign-in does not count: the same refusal must also come from a real session. |

## Where the rounds' tests are

| Round | Permanent folder |
|---|---|
| 1, money and operations | `Regression/Round01`, `Qualification` |
| 2, states | `AdversarialState` |
| 3, integrity | `AdversarialIntegrity` |
| 4 to 13 | `Regression/Round04` to `Regression/Round13` |

The tests are the originals: only the namespace changed. In round 12, one test now makes its own code key instead of reading it from the environment of the round's workflow. The branches and workflows of the rounds stay as they were.

## Money and deleted accounts

The policy, the owner's decision of 2027-01-01 and its behavior are in the [activation matrix](../architecture/module-activation-matrix.md). The tests are `Payments/DeletedAccountMoneyTests` and `Payments/ErasureRaceTests`.
