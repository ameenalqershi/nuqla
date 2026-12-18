# Flutter architecture

Rider, Captain and Control are three thin applications over one shared package, `packages/nuqla_app`. Each application owns its generated Figma screens and its entry point. The package owns everything the screens do. The generated screens stay untouched: they ask a `DesignRuntime` for live text, touch areas and presses, and the package answers.

```mermaid
flowchart TD
  G[188 generated screens in apps/*] --> DR[DesignRuntime in nuqla_core]
  DR --> RT[OriginalDesignRuntime: asks, never decides]
  RT --> CO[RiderComposition, CaptainComposition, ControlComposition]
  CO --> FS[ScreenFeature objects in feature/presentation]
  FS --> SH[ScreenShell: session, fields, navigation, notices]
  FS --> CT[Controllers and desks of the feature]
  CT --> AC[Generated API client]
  CT --> AU[AuthController]
```

## Who does what

| Part | Responsibility | Must not |
| --- | --- | --- |
| `app/original_design_runtime.dart` | Passes each question of a screen to the features, in order, until one answers | Know a screen number, a role's rules or the API |
| `app/compositions/` | Builds the features of one app, their order, and what one hands to another | Hold business rules |
| `app/app_dependencies.dart` | Configuration, the connection, the session and the platform adapters | Be read by features |
| `shell/` | What every screen needs: typed fields, navigation, notices, the session fence | Know a feature other than the session |
| `<feature>/presentation/` | Binds a few original screens to the state of one feature | Open connections or keep secrets |
| `<feature>/` and `<feature>/application/` | State, rules, permissions, retries and the API calls of the feature | Import any `presentation/` |
| `<feature>/data/`, `<feature>/domain/` | Adapters and their contracts, where the feature needs them | Import any `presentation/` |
| `shared/`, `network/` | Small helpers without a feature: money, dates, dialogs, keys | Import a feature |

A `ScreenFeature` answers only for its own slots, presses and gestures, and returns null for the rest. `activate` returns true when the press was handled, false to open the original target, and null when the press belongs to another feature. `pressScreens` lists the screens a feature may answer for, so that a press does not wait for features that have nothing to do with it. Leaving a screen out would silently disconnect its buttons, and a test compares the list with the code.

## Rules

1. A dependency points from screens to state to data. Only `app/` and other `presentation/` files import `presentation/`.
2. No feature imports `app/`. What one feature needs from another is passed to its constructor by the composition.
3. There are no import cycles, between files or between features. The screens of a feature count as a part of their own, because the shell needs the session while the sign-in screens need the shell.
4. The applications never import each other. A feature used by two applications lives once in the package, with one class for each role that behaves differently, such as `CaptainSettlementScreens` and `ControlSettlementScreens` over the same `SettlementDesk`.
5. A file has one responsibility and at most 400 lines. When it grows, move a responsibility out. Do not raise the limit, and do not hide the same class behind `part` files or extensions.
6. The generated screens under `apps/*/lib/features/design/generated` are not edited by hand. `node tools/verify-original-design.mjs` protects them.

[`architecture_test.dart`](../../packages/nuqla_app/test/architecture_test.dart) checks these rules on every run of the package tests.

## Adding or changing a screen

1. Find the feature that owns the original screen: its number is named in the comment above each `ScreenFeature`.
2. Put rules, permissions and requests in the controller or desk of that feature, and test them without widgets.
3. Bind the result to the slots and presses in the feature's `presentation/` file, and add the screen to `pressScreens` when it handles a press there.
4. Register a new `ScreenFeature` in the composition of the app. The order matters only where two features own the same slot or press: the first one that answers wins. Keep `SwitchedOffSlots` last, so that a slot without a feature shows no sample value.
5. Add a widget test against the original screen in `apps/<app>/test`.
6. Run `every_press_answered_test.dart` of the app with its release settings: `flutter test --dart-define-from-file=../../infra/apps/<app>.example.json test/every_press_answered_test.dart`. It asks the features about every press of every original screen, signed in and signed out, and fails on a press that nobody answers unless it names the reason. CI runs it for the three apps.

## Commands that change trips or money

Controllers keep a command, its idempotency key and its revision until the outcome is known. The code that works out what became of a lost answer holds no state of its own: `CaptainCommandReconciler` for offers, trips and cash, and `RiderCommandRecovery` for bookings and cancellations. A refusal that proves nothing changed clears the command. Anything else is asked again with the same key.

Control decisions about money pass through one review screen, `PaymentReviewScreens`, before anything is sent. Report figures pass `ReportScope`, which drops answers that arrive after the session, the filter or the permission changed.
