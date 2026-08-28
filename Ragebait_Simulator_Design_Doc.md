# Ragebait Simulator — Design Doc & Trello Board

## 🚀 MVP BUILD ORDER — DO THESE IN SEQUENCE, DON'T SKIP AHEAD

Everything below is sequenced small-to-big. Finish a phase, playtest it, *then* move to the next — don't build Phase 3 stuff while Phase 1 still doesn't feel fun. The goal of Phase 1 especially is to answer one question as fast as possible: **is tapping to retract a treat actually fun by itself?** Everything else in this doc only matters if the answer is yes.

### Phase 1: Prove the Core Feel (the only goal: is the tap-timing fun?)
- [ ] Set up Unity 6.3 LTS project using the 2D (URP) template
- [ ] Set up basic folder structure + Git repo
- [ ] Placeholder art only — a square for the treat, a square for the dog (no real art yet)
- [ ] Implement ONE pattern only: Direct Lunge, fixed constant speed
- [ ] Implement single tap → retract treat
- [ ] Implement simple binary result: success or miss (no perfect/weak split yet, no score yet)
- [ ] **Playtest checkpoint:** have a few people try it for 30 seconds. Is the timing itself satisfying with zero polish? If not, stop and adjust the core feel before building anything else.

### Phase 2: Make It a Real Loop
- [ ] Split results into Perfect / Weak / Miss timing windows
- [ ] Add combo multiplier as its own runtime class, driven by event channels (see Technical Architecture below)
- [ ] Add score counter + basic game-over screen
- [ ] Add instant one-tap retry (pool the treat/dog objects rather than instantiate/destroy)
- [ ] Add continuous speed increase tied to score (just speed — no new patterns yet)
- [ ] **Playtest checkpoint:** does a 2–3 minute session feel like it has a real risk/reward curve?

### Phase 3: Add Pattern Depth
- [ ] Add Stutter-Fake pattern
- [ ] Add Slow Creep pattern
- [ ] Gate pattern unlocks behind score milestones (see Difficulty Curve table below)
- [ ] **Playtest checkpoint:** are new players able to tell patterns apart within their first few tries? Any "that felt unfair" reactions — trace them back to an unclear tell.

### Phase 4: Juice & Feel
- [ ] Real jump + howl success animation (even simple/rough is fine)
- [ ] Screen shake + particle burst on Perfect Ragebait
- [ ] Core sound effects: bark, treat-retract whoosh, miss/fail sound
- [ ] **Playtest checkpoint:** does it feel satisfying now, or just functional?

### Phase 5: Minimum Viable Shop & Economy
- [ ] Implement basic coin earning (per-run score formula)
- [ ] Build exactly ONE extra skin (proves the skin-swap system works end-to-end)
- [ ] Build minimal shop screen with that one purchasable skin
- [ ] **Playtest checkpoint:** does earning-then-spending coins feel rewarding, even with just one item to buy?

### Phase 6: Launch Housekeeping
- [ ] High score save/persist
- [ ] Privacy policy page (required for both app stores)
- [ ] Analytics SDK integrated (Firebase Analytics or GameAnalytics)
- [ ] Crash reporting integrated (Firebase Crashlytics)
- [ ] Internal test build out to a few real people (TestFlight / Play internal testing)

**Everything else in this doc** — remaining patterns (Double-Fake, Side Approach, Sneaky Sniff), the full Medicine Treat system, remaining skin tiers, ads, daily bonuses, leaderboards — is **deliberately deferred until after Phase 6 proves the core game is fun and stable.** It's all still fully designed and ready below, just not first.

---

## Core Fairness Rule (keep this pinned above everything else)
Difficulty comes from **compressing time and shrinking windows** — never from hiding, randomizing, or lying about a tell. Every lunge, fake, and pattern has a visible + audible signal, always. If a player loses, it should always feel like "I saw it and reacted too slow," never "that came out of nowhere."

---

## Combo & Scoring System (locked in)

| Outcome | What happens | Score | Combo |
|---|---|---|---|
| **Perfect Ragebait** (tap in the tight window right before contact) | Big reaction: jump + howl + rage animation, screen shake, particle burst | High score, scaled by multiplier | Multiplier **+1** (cap it, e.g. x10) |
| **Weak Tease** (tapped early/safe) | Small reaction: dog stops short, mild annoyed bark | Small flat score | Multiplier **resets to x1** — run continues, no death |
| **Missed** (no tap / too late) | Dog gets the treat | — | **Game over** |

This gives players a real choice every round: play it safe and bank a little, or chase the perfect window and risk the multiplier to push the high score. That's your core skill/risk loop in one system.

---

## Fixed Pattern Set (the dog's "move list")

Keep this as a **closed set** of named, recognizable patterns — never fully random behavior. Players should eventually be able to name these like Street Fighter moves.

1. **Direct Lunge** *(the basic/starter move)*
   - Tell: ears perk up → quick head-forward + body lean → lunge
   - One clean motion, single tell, single speed per difficulty tier
   - This is the "tutorial" pattern — teaches the base timing window

2. **Slow Creep**
   - Tell: low posture, tail down, inches forward slowly, builds tension
   - Real danger is a small quick final lunge at the very end — teaches players not to relax just because the approach is slow

3. **Stutter-Fake**
   - Tell: full wind-up (crouch, ears back) — then stops short, resets to neutral instead of completing
   - This is what punishes early tappers — rewards patience
   - Its tell should look *identical at the start* to Direct Lunge — the only fair way to tell them apart is watching if it completes, which is the actual skill being tested

4. **Double-Fake**
   - Two consecutive wind-ups: first is a Stutter-Fake, second is the real lunge
   - Teaches players to judge each wind-up on its own, not by "count patterns"

5. **Side Approach**
   - Same lunge tell, but from an angle instead of head-on — changes where "close enough" reads visually
   - Adds spatial reading on top of timing reading

6. **Sneaky Sniff** *(late-game / "boss" pattern)*
   - Dog looks disinterested (sniffing away, not looking at treat) then does a sharp head-snap tell before lunging
   - Head-snap must be a big, unmistakable, consistent cue — this is your highest-difficulty pattern, so fairness matters most here

**Rule for adding future patterns:** every new pattern needs its own consistent, describable tell before it goes in the game. If you can't describe the tell in one sentence, it's not fair yet.

---

## Post-Success Reaction System (howl variations)

Baseline: **every successful ragebait always triggers a jump + howl.** This is non-negotiable, it's your core "juice" moment.

Add variation through **howl intensity as a telegraph**, not randomness:

- **Standard Bark** (most common) → normal cooldown → next approach starts at normal pace
- **Mad Howl** (bigger animation, longer, maybe a rage-meter flash) → dog re-engages faster/immediately — but because the howl itself is the tell, the player is being warned, not ambushed
- **Double Bark** (rare, unlocks after a score threshold) → triggers back-to-back Double-Fake or Direct Lunge immediately — again, always the same audio-visual signature so it becomes a learnable pattern, not a surprise

This gives you variation and rhythm changes for free, while keeping the "you always saw it coming" rule intact.

---

## Animal Skin System (cosmetic now, personality-ready later)

**For now:** skins are cosmetic only — different sprite/model, different bark/howl sound set, different animation timing "flavor" (e.g. a chihuahua's lunge reads faster/snappier, a goat's reads heavier/slower) but **no actual gameplay/difficulty differences**. This keeps balance simple while still making each skin feel distinct to play.

**Build it future-ready:** structure each animal as a data object (not hardcoded logic) with fields like:
- `moveSet` (which of the fixed patterns it can use — all animals share the same set for now)
- `tellTimingModifier` (currently locked at 1.0 for all animals = no actual timing difference, purely cosmetic anim/sound flavor)
- `soundBank` (bark/howl/growl sound set reference)
- `specialAbility` (empty/null for now — reserved slot for future personality-driven abilities, e.g. a "fast recovery" dog or a "sneakier tells" cat)

This means later you can flip a single modifier per animal to make skins actually play differently, without re-architecting anything.

---

## Extra Life: The Medicine Treat

A single unified system with **three ways in, but only one life per run — they don't stack.**

**1. Pre-run loadout (currency purchase):** in the shop/loadout screen before starting a run, spend coins to equip the Medicine Treat. If equipped, it's armed from the very start of the run — no combo requirement needed. This is the "pay for convenience" path, using the same currency as skins.

**2. In-run skill path (free):** if you didn't buy it, it can still arm itself automatically once you hit a combo multiplier milestone (e.g. **x5**) without a Weak Tease breaking your streak. This rewards sustained good play with a safety net, tied directly into the existing combo system rather than being a random gift — and it's naturally rare/limited since reaching x5 without a slip is genuinely hard.

**3. Ad-based continue (fallback, doesn't stack):** only offered on the game-over screen if the player had **no** Medicine Treat armed at all (didn't buy it, didn't earn it in-run). One-time rewarded-ad continue so nobody's ever fully locked out of a second chance, but it never combines with the other two — if you already had one armed and used it, the ad option doesn't appear again in that run.

**Visual cue:** a small pill visible inside the treat model itself whenever the Medicine Treat is armed — one consistent tell regardless of which path armed it (purchased, earned, doesn't matter, the pill always looks the same).

**Consumption rule:** it only gets used up on an actual miss. If you finish/survive without missing, it just quietly expires — no benefit needed, no waste to feel bad about.

Why this works as a set: it gives you a monetization path (buy it), a skill-reward path (earn it), and a safety-net path (ad continue) — all converging into one clean, capped system so nothing feels exploitable or unfair, and the pill visual keeps it legible no matter how a player got there.

---

## Difficulty Curve (Crossy-Road style: easy to pick up, hard to master)

Two systems scale together off **score**, not time survived (score-based feels more skill-driven and is what players are already optimizing for):

1. **Speed** — increases continuously, steepest in the early game, flattening out later. Late-game difficulty should come from pattern complexity and combinations, not just raw speed becoming unreadable.
2. **Pattern unlocks** — gated at score milestones, introduced one at a time so players build pattern-recognition gradually:

| Score milestone | What unlocks |
|---|---|
| 0–10 | Direct Lunge only, slow pace — this is the tutorial zone |
| 10–25 | Speed ramps up noticeably; Slow Creep introduced |
| 25–50 | Stutter-Fake introduced |
| 50–100 | Double-Fake introduced; speed still climbing |
| 100–150 | Side Approach introduced |
| 150+ | Sneaky Sniff introduced; speed increase flattens — difficulty now comes from patterns combining/interleaving unpredictably (within the fixed set) rather than raw speed |

(Treat these numbers as a first draft to tune in playtesting — the *shape* of the curve matters more than the exact numbers right now.)

---

## Input Buffer: Floor, Never Zero

The grace window around the "perfect" tap starts generous and tightens as difficulty increases, but **never drops below a fixed floor** (e.g. starts around ±150ms, tightens down to a floor of roughly ±80ms and stops shrinking there). This is non-negotiable for fairness — no matter how high the score climbs, a well-timed tap should always register. This is what keeps the "hard but fair" feeling intact even at the highest difficulty, and it's worth protecting even if it means the game technically never gets *frame-perfect* hard.

---

## Currency & Shop Economy

### Shop Prices (locked in)
| Item | Cost |
|---|---|
| Extra Life (Medicine Treat, pre-run) | 50 coins |
| Common skin | 100 coins |
| Uncommon skin | 250 coins |
| Epic skin | 500 coins |
| Legendary skin | 1,000 coins |

### How Coins Are Earned
- **Base earn per run:** ~1 coin per 5 score points (a 40-point run ≈ 8 coins, a 100-point run ≈ 20 coins). Ties currency progression directly to skill — better players naturally earn faster, so the two progression systems reinforce each other instead of feeling separate.
- **Daily first-run bonus:** +15 coins for the first run of the day — low-cost retention hook, keeps players coming back daily.
- **One-time milestone bonuses:** first time ever reaching each difficulty-table score threshold (10 / 25 / 50 / 100 / 150), award a one-time bonus (e.g. 10 / 20 / 40 / 75 / 150 coins). Front-loads new players with coins so their first purchase feels fast, then naturally tapers since milestones don't repeat.
- **Optional rewarded ad for coins:** e.g. +25 coins, capped at ~3/day — gives F2P players a lever to speed up progress without breaking the economy.

### Target Grind Pacing
For a casual player doing ~10 runs/day at a modest average score (~80–100 coins/day):
- **Common skin (100):** achievable within a day
- **Uncommon skin (250):** ~2–3 days
- **Epic skin (500):** ~about a week
- **First Legendary skin (1,000):** ~1.5–2 weeks

This hits "grindy but not a wall" — real progression without a multi-month slog.

### Design Principle: No Randomized Loot Boxes
All purchases are **direct** — players always know exactly what they're buying, never a random roll. This keeps the economy simple to balance, sidesteps the fairness/regulatory concerns that come with gacha-style RNG monetization, and fits a skill-based game better: coins are earned through skill, so they shouldn't then be lost to a random draw.

## Pre-Production & Tech Setup Notes
- **Tunable numbers, not hardcoded:** difficulty curve values, input buffer, coin rates, and prices should live in ScriptableObjects or a config file, not inline in code — ideally hooked into a remote config service (e.g. Firebase Remote Config) so tuning post-launch doesn't require a new app store build.
- **Analytics from day one:** track custom events (which pattern kills players most, average combo reached, coins earned per run) from Phase 1 onward — turns your open playtesting questions into real data instead of guesses.
- **Tutorial/onboarding pass:** plan a gentle forced-first-pattern intro before ramping difficulty, since the whole game depends on players learning to read tells.
- **Git from day one**, even solo — cheap insurance against lost work.

---

## Technical Architecture

### Score Multiplier — Runtime State, Not Saved Data
- Lives in a plain C# class (not a MonoBehaviour, not a ScriptableObject) — something like `RunState` or `ComboController` — that only exists for the duration of one run and resets to zero on every retry.
- Use events, not direct references: `OnComboIncreased(int newMultiplier)`, `OnComboReset()`. UI, screen shake, and audio all subscribe independently rather than the combo system needing to know they exist — this is what keeps adding a new "juice" effect later a 5-minute job instead of a hunt through combo code.
- The multiplier cap (x10) and increment rules should be **data, not magic numbers** — pull them from the Difficulty/Economy ScriptableObjects below, not hardcoded in the combo logic itself.

### Currency & Save Data
- Avoid `PlayerPrefs` for anything beyond quick prototyping flags — it gets messy fast for structured data like "which skins are owned."
- Use a plain serializable `SaveData` class (coins, owned skins list, high score, whether the daily bonus/medicine-treat was already claimed today, etc.), written to JSON via `JsonUtility`, saved to `Application.persistentDataPath`. Human-readable, easy to debug, easy to migrate later.
- Route every read/write through a single `SaveManager` or `EconomyManager` singleton — nothing else touches the save file directly. This one habit is what makes it painless later to add cloud save, Google Play Games/Game Center sync, or a "restore purchases" button without rewriting everything that touches coins.

### ScriptableObjects — Your Designer-Editable Data Layer
Anything you'll want to tune without touching code or rebuilding should live here:
- **Pattern definitions** — one SO per pattern (Direct Lunge, Stutter-Fake, etc.) holding tell duration, speed, and animation/sound references. Retune "how long is the wind-up" from the Inspector, no code changes.
- **Difficulty tier list** — an SO (or list of SOs) encoding the milestone table: score threshold → speed multiplier → patterns unlocked. Your entire difficulty curve sitting in one tunable asset.
- **Skin definitions** — id, name, rarity, price, sprite/prefab reference, sound bank reference. New skin = new SO asset, not new code.
- **Animal data** — moveSet, tellTimingModifier, soundBank, specialAbility slot (already covered above).
- **Economy config** — coin-per-score-point rate, daily bonus amount, milestone bonus table. Keep local defaults here; this is also the best candidate to later mirror into Firebase Remote Config for live post-launch tuning.

### ScriptableObject Event Channels (recommended pattern)
A small SO that acts as a broadcastable event (e.g. `OnPerfectRagebaitEvent`, `OnMissEvent`). Systems that need to react — score, combo, VFX, audio, analytics — each subscribe independently, with zero direct references to each other. This is a well-established Unity pattern (see Ryan Hipple's "Game Architecture with Scriptable Objects" talk) and it's specifically what keeps a growing feature list from turning into a tangle of cross-referenced scripts as the game grows.

### Object Pooling
Pool the treat, dog, and any particle/VFX objects rather than instantiating/destroying them every retry. Retries need to be instant (per your own design goals) — pooling avoids the small but real GC/allocation hitches that instantiate/destroy causes, which matter more on lower-end phones than on your dev machine.

### Game State Management
A simple state machine (enum or small state-pattern class) driving which screen/mode is active: `MainMenu`, `Gameplay`, `Paused`, `GameOver`, `Shop`, `Settings`. Every screen transition goes through this one place — makes it much easier to reason about "what can happen from here" as you add more screens/flows later.

---

## Screens & Navigation Flow

**For MVP, four screens plus your shop/customize question:**
- Main Menu
- Settings
- Shop
- Main Gameplay Loop

**Recommendation on Shop vs. separate Customize scene:** combine them into **one screen with two tabs** — "Shop" (buy new skins with coins) and "Inventory/Equip" (select which owned skin is active). Reasons:
- Fewer screens to build and maintain for MVP — one screen, two states, instead of two full screens with their own navigation
- Buying and equipping are closely related actions in the player's head ("I want to look like this dog") — keeping them in one place reduces navigation friction
- Easy to split into a separate Customize scene later if the shop gets crowded (e.g. once you have treat skins, hand skins, and animal skins all separately) — this is a UI layout decision, not an architecture one, so it's cheap to change later

**Recommendation on scene structure:** build this as **one Unity scene with a UI screen/panel system**, not separate scenes per menu (MainMenu.unity, Shop.unity, etc.). A single persistent scene with panels toggled by the Game State Manager above means instant transitions with no loading screens — feels much more like a native mobile app, and it's the standard approach for hyper-casual games where speed of retry/navigation is part of the feel.

**Settings screen — minimum scope for MVP:**
- Sound effects on/off
- Music on/off
- Restore purchases (required by app stores once you have any purchases)
- Link to privacy policy
- App version number (helpful for your own bug reports later)

---

## Estimated Timeline (at ~2 hours/day)

Assumes moderate Unity familiarity — double these estimates if learning Unity from scratch alongside building.

| Phase | Active hours (rough) | Calendar time @ 2 hrs/day |
|---|---|---|
| Phase 1: Core Feel | 8–12 hrs | ~1 week |
| Phase 2: Real Loop | 15–20 hrs | ~1.5–2 weeks |
| Phase 3: Pattern Depth | 10–15 hrs | ~1–1.5 weeks |
| Phase 4: Juice & Feel | 15–20 hrs | ~1.5–2 weeks |
| Phase 5: Shop & Economy | 15–20 hrs | ~1.5–2 weeks |
| Phase 6: Launch Housekeeping | 10–15 hrs | ~1–1.5 weeks (plus app store review lead time, not active work) |

**Total: roughly 75–100 active hours, or about 2–2.5 months of calendar time**, plus 1–2 weeks of buffer for app store review and the inevitable "this took longer than expected" moments — build that slack in rather than be surprised by it.

### Other Practical Recommendations
- **Placeholder-to-launch art:** use free asset packs (e.g. Kenney.nl) for animals/UI as a starting point rather than hand-drawing everything — swap in custom art once the core loop is proven fun.
- **Cheap animation approach:** simple sprite squish/stretch/scale tweens (e.g. via DOTween, free) get most of the "juice" feel for a fraction of the time of full frame-by-frame animation.
- **Test on a real low/mid-tier phone early** — mobile performance issues (frame drops, touch latency) show up on real hardware, not simulators or a dev machine.
- **Start App Store/Play Store developer account setup early**, in parallel with development — Apple's approval especially can take a few days, don't leave it to the week you're ready to submit.
- **Basic ASO (App Store Optimization):** icon, screenshots, short description — worth 1–2 dedicated sessions near the end, since this game will likely rely on organic/TikTok-driven discovery.
- **Soft launch to friends/a small group** before public launch to catch obvious bugs and "is this actually fun" feedback early.

---

## TRELLO BOARD STRUCTURE

### List: 🚀 MVP — Do These First (in order, top to bottom)
*(Mirrors the phased build order above — copy phases 1–6 in as individual cards or checklists in this one list, in order. Everything in the other lists below is post-MVP.)*

### List: 🎯 Core Design (locked decisions — reference only)
- [ ] Core loop: single tap to retract treat
- [ ] Timing window: perfect / weak / miss (3-tier)
- [ ] Combo system: perfect = +1 multiplier, weak = reset to x1, miss = game over
- [ ] Fairness rule: all difficulty via speed/window compression, never randomized tells

### List: 🐕 Animation & Feel
- [ ] Design Direct Lunge animation (ears up → lean → lunge)
- [ ] Design Slow Creep animation (low posture, slow approach, quick final snap)
- [ ] Design Stutter-Fake animation (shares start with Direct Lunge, aborts mid-way)
- [ ] Design Double-Fake sequencing (Stutter-Fake into real lunge)
- [ ] Design Side Approach variant (angle change on existing lunge anim)
- [ ] Design Sneaky Sniff animation (disinterest pose → head-snap tell → lunge)
- [ ] Design success reaction: jump + Standard Bark
- [ ] Design success reaction: jump + Mad Howl (bigger/longer variant)
- [ ] Design success reaction: Double Bark (rare, re-engage trigger)
- [ ] Design fail reaction: dog gets treat / "grab" animation
- [ ] Screen shake + particle burst on Perfect Ragebait
- [ ] Weak Tease "safe" mild reaction animation

### List: 🔊 Audio
- [ ] Bark/growl audio layered with visual tell (don't rely on visuals alone)
- [ ] Distinct sound per howl type (Standard / Mad / Double)
- [ ] "Whoosh" sound for treat retract
- [ ] Fail sound (treat grabbed)
- [ ] Combo multiplier increase sound/sting

### List: ⚙️ Core Programming
- [ ] Implement single-tap input → retract treat
- [ ] Build timing window detection (perfect/weak/miss zones)
- [ ] Implement combo/multiplier system as plain C# runtime class (not saved data), driven by event channels
- [ ] Build pattern state machine for the 6 fixed patterns
- [ ] Implement input buffer with hard floor (starts ~±150ms, tightens to a floor of ~±80ms, never goes lower)
- [ ] Implement score-based difficulty curve: speed ramps steep early, flattens late (see difficulty table)
- [ ] Implement pattern unlock gating at score milestones (see difficulty table)
- [ ] Game over / retry flow (instant restart, one tap)
- [ ] Build SaveManager/EconomyManager singleton (JSON save via Application.persistentDataPath, not PlayerPrefs)
- [ ] High score save/persist (through SaveManager)
- [ ] Build animal data object system (see Animal Skin System section) — data-driven, not hardcoded per-animal logic
- [ ] Create ScriptableObjects: Pattern definitions, Difficulty tier list, Skin definitions, Economy config
- [ ] Set up ScriptableObject Event Channels (OnPerfectRagebait, OnMiss, OnComboIncreased, OnComboReset, etc.)
- [ ] Implement object pooling for treat/dog/VFX (avoid instantiate/destroy on every retry)
- [ ] Build Game State Manager (MainMenu / Gameplay / Paused / GameOver / Shop / Settings)

### List: 🎨 Meta / Progression
- [ ] Implement coin earn: ~1 coin per 5 score points per run
- [ ] Implement daily first-run bonus (+15 coins)
- [ ] Implement one-time score-milestone coin bonuses (10/20/40/75/150 at 10/25/50/100/150 score)
- [ ] Implement rewarded-ad coin bonus (+25 coins, capped ~3/day)
- [ ] Build shop screen with locked-in prices (Extra Life 50, Common 100, Uncommon 250, Epic 500, Legendary 1000)
- [ ] Skin system: unlockable animals (cat, goat, capybara, chihuahua, etc.) — cosmetic only for now
- [ ] Build animal data object structure (moveSet, tellTimingModifier, soundBank, specialAbility slot) so skins are personality-ready later without rework
- [ ] Unique bark/howl/growl sound bank per animal skin
- [ ] Unique animation "flavor" per animal skin (snappier vs. heavier timing feel, cosmetic only, no real timing difference yet)
- [ ] Cosmetic hand/treat skins (optional stretch goal)
- [ ] Medicine treat extra-life system: three entry paths (pre-run purchase, x5 combo skill-earn, ad-continue fallback), capped at one life per run
- [ ] Shop/loadout screen: pre-run purchase of Medicine Treat using coin currency
- [ ] Pill visual asset inside treat model, shown consistently whenever armed (any path)
- [ ] Medicine treat consume-on-miss logic (continue run instead of game over)
- [ ] Game-over screen: rewarded-ad continue option (only shown if no Medicine Treat was armed at all this run)

### List: 🖥️ Screens & UI
- [ ] Main Menu screen (Play, Shop, Settings buttons)
- [ ] Main Gameplay screen (score, combo, medicine-treat indicator)
- [ ] Shop screen with two tabs: Shop (buy) and Inventory/Equip (select active skin)
- [ ] Settings screen: sound toggle, music toggle, restore purchases, privacy policy link, version number
- [ ] Game Over screen: score, high score, retry button, ad-continue option (if applicable)
- [ ] Build single-scene UI panel system driven by Game State Manager (no per-menu scene loads)

### List: 🧪 Testing / Playtesting
- [ ] Playtest: can new players correctly read Direct Lunge within first 3 tries?
- [ ] Playtest: does Stutter-Fake feel "fair" or "cheap" to new players?
- [ ] Playtest: is the perfect-timing window too tight/too generous at each difficulty tier?
- [ ] Playtest: do players understand the multiplier reset on Weak Tease without it being explained?
- [ ] Collect "that felt unfair" moments specifically — trace each one back to a tell that wasn't clear enough

### List: 📱 Launch Prep
- [ ] Source placeholder/starter art from free asset packs (e.g. Kenney.nl)
- [ ] Add DOTween (or similar) for cheap juice tweens (squish/stretch/scale)
- [ ] Test build on a real low/mid-tier phone, not just simulator/dev machine
- [ ] Start Apple Developer + Google Play Console account setup early (in parallel with dev)
- [ ] App icon design
- [ ] App Store/Play Store screenshots
- [ ] Short store description / ASO pass
- [ ] Soft launch to friends/small group before public launch

### List: 💡 Backlog / Future Ideas
- [ ] Daily challenge mode
- [ ] Leaderboards (global/friends)
- [ ] Additional patterns beyond the fixed 6 (must follow the one-sentence-tell rule)
- [ ] Seasonal/limited-time animal skins

---

## Decisions Log (resolved questions)
1. **Animal skins:** cosmetic only for now (sound + animation flavor), built on a data-driven system so personality-driven abilities can be added later without rework.
2. **Difficulty threshold:** score-milestone gated pattern unlocks, combined with continuous speed scaling that's steep early and flattens late — see Difficulty Curve table above.
3. **Input buffer:** has a hard floor it never shrinks below, to guarantee the game always feels fair and responsive even at max difficulty.
4. **Extra life system:** unified Medicine Treat with three entry paths (pre-run purchase, in-run combo skill-earn, ad-continue fallback), capped at one life per run, always shown as a pill inside the treat model when armed.
5. **Shop economy:** prices locked (Extra Life 50 / Common 100 / Uncommon 250 / Epic 500 / Legendary 1,000 coins), earned via per-run score-based coins + daily bonus + one-time milestones + capped rewarded ads. No randomized loot boxes — all purchases direct.
6. **Architecture:** combo/multiplier as transient runtime state (not saved), currency/save data as JSON via a single SaveManager (not PlayerPrefs), ScriptableObjects for all tunable design data (patterns, difficulty, skins, economy), ScriptableObject event channels for decoupled systems, object pooling for retry performance, single Game State Manager driving screen transitions.
7. **Screens:** Main Menu, Gameplay, Shop (combined with equip/inventory as two tabs on one screen), Settings — built as one scene with a UI panel system rather than separate scenes, for instant no-load-screen transitions.

## Open Questions To Bounce Back On Next
1. Exact score milestone numbers in the difficulty table are a first draft — needs playtesting to tune.
2. Exact input buffer values (±150ms start / ±80ms floor) are a first draft — needs playtesting/feel-testing on real devices.
3. Exact coin-earn rate and milestone bonus amounts are a first draft — needs tuning once you can playtest real average scores.
4. Confirm the Shop+Inventory combined-tab approach still feels right once you actually have several skins/items to browse — may want to split into a separate Customize scene later if it gets crowded.
