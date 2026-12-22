# Spooner Systems

> [!IMPORTANT]
> **This page is the only official Spooner Systems.** Copies, ports and changed
> versions from anywhere else aren't made, checked or supported by us, and you
> use them at your own risk. The app only installs updates from here.

A live cockpit dashboard for **Star Citizen**. It shows your ship, power,
flight data, contracts and your own vitals on a second screen or in a floating
window, so you can hide the in-game HUD and still see everything. Tap its
buttons to press your own keybinds in the game.

**Beta 0.1.78 - for invited testers. Please don't share the files or the link.**

Unofficial and fan-made: not affiliated with, endorsed or supported by Cloud
Imperium or Corsair (please don't ask CIG support about it). Star Citizen(R),
Squadron 42(R), RSI(R) and Cloud Imperium(R) are trademarks of Cloud Imperium
Rights LLC; the ships, their models, names and all other game content belong to
Cloud Imperium Rights LLC and Ltd. Free and never for sale: if you paid for it,
you were misled. As-is and at your own risk, and following Star Citizen's own
terms is up to you. See [LICENSE](LICENSE) for what you may and may not do with
it, what it does with the game, and exactly what leaves your PC.

---

## What you need

- Windows 10 or 11 (64-bit)
- Star Citizen
- Microsoft Edge WebView2 Runtime. It is part of Windows 11 and almost every
  Windows 10 PC already has it. If the app says it can't start its web engine,
  install the "Evergreen Standalone Installer" from
  <https://developer.microsoft.com/microsoft-edge/webview2/>.
- An internet connection (the 3D ship view loads its 3D library online).

Nothing else to install.

## Install

1. On this page, open **Releases** (right-hand side), and under the newest
   release click **Source code (zip)** (about 920 MB, mostly ship models).
2. Unzip it somewhere you can write to, for example `Documents\Spooner Systems`.
   Not inside `Program Files`.
3. Open the unzipped folder and double-click **Start Spooner Systems**.

Windows may say "Windows protected your PC" the first time, because the app is
new and not code-signed. Click **More info**, then **Run anyway**.

## First start

The first time it opens, one window walks you through four steps: the terms,
**which screen** it shows on (and whether it fills that screen or floats in a
window), signing in with Twitch or Discord for the social side (or not), and
notifications over the game. Then:

1. Tap the **spanner** (top right) to open Settings. Its sections are down the
   left, and **FIND A SETTING** at the top finds any setting by name.
2. In **GAME AND KEYS**, under **Game Folders**, click **FIND**. If it doesn't find your game, click
   **ADD FOLDER** and pick the folder that holds `LIVE` (and `PTU`), usually
   `C:\Program Files\Roberts Space Industries\StarCitizen`.
3. If a build shows a cross next to "TELEMETRY IN USER.CFG", click
   **SWITCH ON TELEMETRY**, then restart the game. This adds the game's own
   telemetry setting to its `USER.cfg` (your old file is backed up next to it).
4. Start Star Citizen and get in a ship. The badge at the top changes from
   DEMO to **LIVE**.

Until the game is sending data, the dash runs a demo so you can look around.

## How it shows on screen

- You pick the screen at first start. **Settings > GENERAL > SCREEN** changes it any
  time: a map of your screens, **AUTOMATIC**, **FILL THE SCREEN** or
  **FLOATING WINDOW**, and **IDENTIFY SCREENS** (shows each screen's number
  on it). Switching between filling and floating restarts the app.
- On **AUTOMATIC** it fills a 2560 x 720 screen (like the Corsair Xeneon Edge),
  else another 32:9 screen that isn't your main one.
- Otherwise it opens as a **floating window**: drag any edge to resize it
  (16:9 up to 32:9), drag an empty part of the top bar to move it, and click
  the **pin** to keep it on top of the game.
- It has a taskbar button like any app: click it to minimise or bring it
  back, right-click it and **Close window** to quit.
- Right-click the **tray icon** (bottom right of the taskbar) to change the
  **Screen**, keep it on top, reload, or **Quit**. Double-click the tray icon
  to bring the window to the front.
- **Game overlay** (on-screen notifications; set at first start, and
  Settings > OVER THE GAME or tray icon > Game overlay changes it):
  invites, friend requests, join requests and beacons also show as a banner at
  the top of the game's screen while Star Citizen is in front, so you know to
  answer in the app. You can't click it and it never takes the mouse or
  keyboard from the game. It needs the game in **Borderless** (Windows lets
  nothing draw over exclusive Fullscreen), and it's hidden from OBS.
- **Stick inputs** (Settings > OVER THE GAME, off until you turn it on): what
  your ship is being told to do, drawn over the game: a STRAFE box and a PITCH ·
  YAW box with a dot each, BOOST and ROLL stacked between them, and an up/down
  bar beside the strafe box. Each one follows whatever you've bound to it in
  your Star Citizen keybinds: stick axes (with the game's own invert settings),
  stick buttons, keys and mouse buttons. Mouse steering isn't shown (the game
  doesn't say where its mouse "stick" is). Stick not resting in the middle? Let
  go of it and press **CALIBRATE**. Drag it on the little screen in Settings to
  place it (bottom middle to start); show it only while you're in a seat, or
  always; three sizes and a background you can see through. Like the banner it
  needs **Borderless** and can't be clicked; unlike the banner, OBS can capture
  it, for showing your inputs on stream. The keys are only checked as held or
  not, for the ones you've bound, and nothing is kept.

It never takes the keyboard from the game: clicking it doesn't pull the game
out of focus.

## Using it

- **Tabs**: ON FOOT, FLIGHT, GROUND, MFD, SOCIAL, ORG, KEYBINDS, MINING,
  BLUEPRINTS. **AUTO SWITCH** follows what you're doing.
  - **Right-click a tab** and pick **OPEN ... IN ITS OWN WINDOW** to have that tab
    in a window of its own (move it, resize it, pin it on top, close it with its
    X). While it's out it leaves the tab bar; closing the window puts it back.
  - **Right-click a panel** (HYDRATION, VELOCITY, POWER, the EVENT LOG...) or an
    **MFD** for that one panel in a small window of its own. Drag it to move it,
    drag an edge to resize it (from half to twice its size; it keeps its
    shape), and use the pin and X in its corner. The MFD tab always keeps four
    MFDs: the screen that showed a page you popped out moves on to another one.
    Every panel in **MINING** and **BLUEPRINTS** has a small button in its title
    that does the same. The windows keep up with each other.
  - Settings > LOOK AND LAYOUT > **TABS ON THE BAR** turns tabs you don't use off the bar.
- **Cockpit lock**: stops accidental clicks. To unlock with the mouse,
  **hold** the lock button for a second.
- **Buttons that press keys** (power, landing gear, lights, flight assists,
  countermeasures...): the dash presses *your* keybind for that action, and
  only while Star Citizen is the window in front.
  - Settings > GAME AND KEYS > **DASH BUTTON KEYS** says how many it can press,
    and **THE DASH PRESSES** in the KEYBINDS tab lists them. It reads your own
    keybinds; the dash can only press keyboard keys, not stick buttons.
  - **ADD KEYS FOR THE REST** gives any action without a keyboard key
    a spare one. It only changes your keybind file with the game closed, and
    backs it up first.
- **Contracts** (the drawer on the right): the ones you hold, with their steps.
  Each shows the **reputation** it pays and whether it can give a
  **BLUEPRINT**. Tap the open one's **POSSIBLE REWARDS** for the list. These
  come from the game's own files, so you don't need a language file. Tap a
  blueprint's name to open it in **BLUEPRINTS**. A few
  contracts don't say which kind they are, and those show no rewards.
  If one stays after you've abandoned it (the game doesn't always say a broken
  contract is over), open it and tap **REMOVE** twice. That only takes it off
  this list, not out of the game, and **PUT BACK** under the list undoes it.
- **KEYBINDS tab**: every action in the game, with your binds beside the
  game's defaults.
  - Search by name or key, or press **PRESS TO FIND** and press a key, mouse
    button or stick button to see what it does. **CLASHES** shows keys doing
    two things at once.
  - Click a keyboard, mouse or stick cell and press to bind it. Axes ask you to
    confirm. It only saves with the game closed, keeps a backup of every
    change, and **PUT THESE BACK** returns your binds to how it first found them.
    Changes you make in the game's own controls menu show here when you leave it.
  - **YOUR DEVICES**: your sticks and pedals. Press a button or move an axis
    and every row using it lights up. Click a device to see only its binds.
  - **Controller** (Xbox-style, the game's "gamepad"): press a button on it
    and it gets its own CONTROLLER column and card. Bind, find and search work
    as for the other devices. A PlayStation pad counts only through Steam Input
    or DS4Windows; otherwise the game treats it as a stick.
  - **PROFILES**: save your binds to give to friends (**SHARE**), and load
    someone else's, either replacing yours or adding to them (with the game
    closed). Setting up sticks for the first time, or the game is open? Use
    **PUT IN THE GAME'S PROFILES**, then pick it in the game under Options >
    Keybindings > Control Profiles.
- **BLUEPRINTS tab** (new): every blueprint, what it needs and who gives it.
  - Search by item, maker or material, or narrow it by type, kind and size.
    **OPEN TO ME** keeps the ones your ranks can get, **HIDE WHAT I HAVE** the
    ones still to find, **NO MISSION TOO** adds those no mission gives.
    **MY BLUEPRINTS** shows only the ones you have.
    A search always looks through every blueprint.
  - **RECIPE**: tick off what you've gathered. Tap an underlined ore for where
    to mine it. The slider shows what your materials' quality changes.
  - **MISSIONS THAT GIVE IT**: who offers it, where, the rank it needs and how
    many blueprints it picks from. Tap one to see the others.
  - **HUNTING**: the star adds a blueprint. Drag the list into your order; the
    total at the bottom is what's still to gather for all of them. The ones
    that can be mined go into **MINING** > **SIGNATURES** > **TARGETS** by
    themselves.
  - **REPUTATION**: the game doesn't tell apps your rank, so set it here with
    − and +. Tap a faction to see its blueprints.
  - Blueprints you've been given are ticked from your game logs. Older ones may
    be missing: press **DON'T HAVE IT** to mark one as yours.
  - **WIKELO**: his ships and items, what he wants for each, and the same
    checklist and hunting list.
- **MINING tab** (new): what a scanned rock is. Type the RS number your scan
  shows (or tap one in **SIGNATURES**) and it says the ore, how many rocks,
  what's in them and how hard they are to crack. The numbers come from the
  game's own files. In space, salvage panels show as 2,000 each, and a number
  no rock fits is salvage debris (a wreck or ship parts); on a planet or moon
  it shows the likely mixes. Hand and ROC deposits only count on a surface and
  asteroids only in space (when the game sends telemetry it knows which;
  without it, it guesses space).
  - **AUTO-READ** (off until you switch it on, in the RS SCAN title): the app
    reads the number off your screen while you scan, with Windows' own text
    reader. Nothing is installed, and the picture is never saved or sent. The
    tab fills itself in, and an alert at the top of the game screen names the
    ore. It only looks while Star Citizen is in front (and, when the game sends
    telemetry, only while you're in a seat, in any ship or vehicle: miners,
    salvagers or anything else), and only while **MINING** is open, on the bar
    or in its own window. On any other tab it does nothing, except at a refinery
    terminal (see **REFINERY** below). While it's on,
    AUTO SWITCH leaves you on MINING until you pick another tab. It checks the middle of the screen, where the number
    shows, most often, so the alert comes up quickly, and it never reads the
    dash's own windows if you have them over the game. The alert needs
    Borderless or Windowed, like the other notifications. Its size, background
    and place (drag it on the little screen): Settings > OVER THE GAME >
    **MINING SCAN**, with **TEST** to see it; OFF there keeps AUTO-READ filling
    in the tab with nothing over the game.
  - **BREAK** (new): can your lasers break the rock in front of you, and what
    throttle to set. Two tabs on the left edge, **CALC** (the RS keypad) and
    **BREAK**, slide in and out; tap the open one to put it away. With
    AUTO-READ on, it reads the mass, resistance and instability off the game's
    **SCAN RESULTS** panel, and the alert over the game gives the answer: CAN
    BREAK, ONLY JUST, SHORT BURSTS (too strong even at the laser's lowest, so
    fire on and off), NEEDS 2 LASERS or CAN'T BREAK. Distances are the ones on
    the game's LASER RANGE gauge, not the metres on the rock. BREAK empties
    again when the panel goes away or you switch to Extraction Mode, and there's
    no alert in that mode; numbers you typed in stay.
    Without it, tap each number and type it in; if the resistance is red or
    green, your laser is already counted in it, so switch that over on its
    keypad. Set your lasers and modules once for each ship with **CHANGE
    SETUP** (Prospector, MOLE, Golem, Hyun): the game says which ship you're
    in, but not what's fitted. Tap a gadget to see what it would do before you
    use one. On a MOLE, tap a laser to leave it out. A number it isn't sure of
    isn't shown; instability is the hardest to read, so it may show a dash,
    above all at 1080p. The throttle is worked out from the game's own
    figures, so use it as a starting point and watch the charge.
  - **What's in the rock, and your hold** (new): aim at a rock with AUTO-READ on
    and **WHAT IT IS** shows what it's made of, each part's quality, its share
    and how many SCU that is, then what's in your hold, how much room is left
    and the top five ores in it. It stays there after you look away. A new scan
    number brings the RS answer back; **RS NUMBER** and **ROCK + HOLD** at the
    top switch between them. A number it can't read shows as ?, and one worked
    out from the others has a ≈ in front. The quality sits in a box in the ore's
    colour, stronger the better it is; from A up, the whole row lights up.
  - **QUALITY**: the eight values a quality can come out as for that ore, and
    how its odds of a high one compare (by rarity, in Pyro, at Nyx's
    rock-cracker sites). The letters F to S are players' shorthand.
  - **Where it spawns**: tap an ore or mineral's name in **SIGNATURES** for the
    top five places in each system, with its share of the rocks there. Asteroid
    fields are named by their Lagrange points (HUR L1, PYR5 L1-L5...).
  - **SIGNATURES**: **MINERALS** (hand and ROC mining, with quality; every hand
    deposit shows the same RS, so look at the rock), plus a **search** by name
    or place (Daymar, Aaron Halo, HUR L1).
    - **TARGETS**: star an ore to keep it here. What the blueprints you're
      hunting still need is added at the top, with how much, and goes as you
      tick it off.
    - **BLUEPRINTS**: the ones you're hunting and their parts. Tap a part once
      you have it.
  - **REFINERY** (new, in SIGNATURES): your refinery orders and when each is done.
    - **By itself**: with AUTO-READ on, open the refinery terminal in game and
      your orders are added: the station, the ores and the time left. Look at
      it again any time to put the time right. It looks for the terminal only
      while you're on foot at a station with a refinery, whichever tab is open;
      the picture is never saved or sent. Star Citizen's log says nothing when
      you make an order, so the terminal has to be on screen.
    - **By hand**: **ADD ORDER**, then the station, ores, method, hours and
      minutes left, and a note. EDIT or DELETE any order.
    - **One alert**, when the whole order is done: on the dash, and over the
      game if ON-SCREEN NOTIFICATIONS are on. It stays in the list as READY, with
      a number on the MINING tab, until you press CLEAR.
    - If the game's log says an order is done, that counts too, even one the dash
      never saw. The log says where, not which one, and often only at login.
- **Layout**: hold a tab, tile or panel title for half a second, then drag it
  onto another to swap them. **PUT MOVED THINGS BACK** (Settings > LOOK AND LAYOUT) undoes it.
- **MFD tab**: pick the page for each screen from its name at the bottom.
- **Ship hologram**: by default it follows your ship, banking into turns and
  pitching with climbs. Drag it to look around. Settings > GENERAL > **SHIP HOLOGRAM** has
  other options.
- **SOCIAL tab** (new, an early test): a party with your friends while you play.
  - Press **START A PARTY** for a short code, and give it to your friends. They
    tap the boxes under **HAVE A CODE?**, type it and press **JOIN**. Each
    session gets a new code, and the party ends when everyone leaves.
  - The list shows everyone in the party: online (green), away (orange: game
    shut and nobody at the app for 5 minutes) or offline (red: lost contact; out
    of the party after 2 minutes). Closing the app leaves the party. Also their
    ship, and where they are. Friends in the same place as you appear beside you as
    holograms, with their hull and shields. Tap a ship for its details.
  - Everyone aboard one ship, seated or walking about inside it, is one
    hologram: its hull and shields come from whoever is in the pilot's seat,
    and the rest are listed as its crew (pilot, gunner, or aboard). For this
    the party also sees which ship you're aboard and whose it is.
  - The party leader can make squads: tap a name and pick a letter.
  - **Quick messages**: tap a name, then the chat icon, and pick a phrase or an
    emote (there's no typing). The whole party sees it by your name.
  - The leader can switch the party to **PRIVATE**: then only the leader can
    invite friends or send beacons for it.
  - The leader can take someone out of a squad or out of the party (squad
    leads can take people out of their own squad). Someone taken out of the
    party can't rejoin with that code: they wait for a new party.
  - Where people are needs the game to report locations (Star Citizen 5.0).
    On builds that don't, you still see ships and status, but nobody is shown
    beside you.
  - With no game running, the tab plays a made-up demo party until a real
    person joins.
- **Player cards**: tap a player's name (friends list, LOOKING FOR GROUP, the
  party, an org's members) for their card: their org and how it stands with
  yours (and the org they're in as an affiliate, under it), friends you share, ADD FRIEND, INVITE TO PARTY, BLOCK and REPORT.
  Blocking someone hides you, and your groups, from each other.
- **ORG tab** (new, an early test; needs a Twitch or Discord sign-in): make an org, or
  find one and join it. You can be in one main org and one affiliate. Someone
  who joined an org as their second one shows **AFFILIATE** by their rank.
  - **Right-click an org** (a card in the browser, a DIPLOMACY row, your orgs
    along the top, the org on a player card) and pick **OPEN ... IN ITS OWN
    WINDOW** for its page and members in a window of their own.
  - **ORG BROWSER**: browse orgs by activity, region, language, play times
    and size, or search for a member. **MEMBERS** opens a public org's page with
    who's in it. Join, apply with a short message, or wait for an invite.
  - **CREATE ORG**: make your own and lead it (needs a Twitch or Discord
    sign-in). If you're in an org already, the new one is your affiliate.
  - In your org: **MEMBERS**, **APPLICATIONS**, **RANKS & PERMISSIONS** (the
    leader decides what each rank may do), **BANS**, and the **ORG PAGE**
    (what others see, and whether the org is **PUBLIC** - in the browser, anyone
    can see who's in it - or **PRIVATE**: members only, join by invite).
  - **Roles**: ranks with **SET ROLES** (the top 3 to begin with) give members
    their role (SET ROLE... on a member) and can add the org's own roles, up
    to 12, under RANKS & PERMISSIONS. Your officers set your role.
  - **CALENDAR**: post ops with roles. Say GOING, MAYBE or CAN'T MAKE IT, or
    join the **STANDBY** line for a full role and move up when a spot opens.
    Everyone going gets a pop-up 15 minutes before, and a party is started for
    them then (**OP PARTY**). **OPEN SPOTS TO LFG** posts the empty spots as a
    LOOKING FOR GROUP group.
  - **DIPLOMACY**: ally with another org (both must agree) or mark one
    hostile. Their tag shows by players' names: green for allies, red for
    hostile. Allied orgs see each other's ops and can join them as guests.
    **SEE** (or the org's name) opens an org's page.
  - **Tap an org's name** wherever it shows (the browser, invites, a player
    card) to open its page. In the browser, the leader's name opens their
    player card.
  - **ORG BEACON** and **ORG LFG**: a beacon to everyone in your org, or a
    group only your org sees.

## Updates

The app checks for new versions by itself. When one is out, an amber
**UPDATE AVAILABLE** line appears under the name at the top: click it (or go to
Settings > **HELP AND UPDATES**) and press **INSTALL**. It downloads the update, installs
it and restarts. Your settings are kept.

## Good to know

- Everything runs on your PC, and the dash's own page is only served to this PC.
  What does leave it is listed in LICENSE (section 6). Once a day the app tells
  the party server it's running, with a random number it made for itself and its
  version, so we know how many people use it; **COUNT ME** (Settings > HELP AND UPDATES) turns that
  off. And while you're in a party on the SOCIAL tab, your player name, ship, hull,
  shields, flight mode, speed and the place you're in are sent to the party
  server (party.citizenspooner.com) for the others in that party. Your ship and
  place are passed on live and never saved: leave the party (or close the app)
  and they're gone. The server saves only who is in the party, so a restart
  doesn't end it.
- **Friends** (SOCIAL > FRIENDS, or the **FRIENDS** and **+** buttons at the
  bottom right of every other tab): in a party, tap someone's name and choose
  ADD FRIEND; once they accept, you see when each other is online and can
  invite each other straight to a party. Your friends list is kept on your PC,
  unless you **sign in with Twitch or Discord** (asked once at the start, or
  Settings > SOCIAL AND ACCOUNT): then it's kept with your account and comes back on
  another PC or after a reinstall. Signing in with the other one too links them:
  one friends list and org, and either sign-in gets you to it (the app asks
  first). Everyone is shown by their Star Citizen name; a sign-in only shows
  as a Twitch or Discord mark.
  While the app is open and you have a friend (or are in a party), it stays
  connected to the party server so friends can see you're online and invite
  you. The server saves your player name and friend code, until 30 days after
  you last connected. **APPEAR OFFLINE** in the FRIENDS panel hides
  you, **FRIEND REQUESTS** switches requests off, and an invite always asks JOIN
  or NO first (it goes after 20 seconds). A friend who's in a party shows
  **JOIN** (an open party: you go straight in) or **REQUEST** (a private party:
  its leader gets asked and lets you in or not), and the party sees who joined.
  The **+** next to FRIENDS shows your friend code, and sends a request by
  someone else's. **MOVE TO A NEW APP** (Settings > SOCIAL AND ACCOUNT) links two copies of the app
  (another PC, a reinstall) so they share one friends list. Friends in your org
  show its tag by their name, and the panel's **ORG** view lists just them.
- **Beacons** (SOCIAL > BEACON): call for **medical help**, **reinforcements**,
  **mining** help (breaking rocks) or **fuel**; swipe or tap the arrows for the
  next kind. A beacon starts a party if you're not in one. **SEND TO** picks who
  gets it: **ORG** (everyone in your org if your rank may send org beacons,
  otherwise your friends in it) or **FRIENDS** (the ones who've switched that
  kind on), or
  **ALL**: your friends, plus anyone using Spooner Systems on **your game
  server** who has switched on **ALSO FROM ANYONE ON MY SERVER**. Tapping ACCEPT
  joins your party. People already in your party get it too (if they've
  switched it on) and answer **ON MY WAY**, which tells you they're coming. It
  sends your name, where you are and your party code. Getting beacons is
  **off** until you tick each kind you want, and beacons from people who aren't
  your friends or in your org also need that extra switch. While it's on, and when you send to
  ALL, the app tells the party server which game server you're on (the id in
  the game's log, never its address).
- It reads the game's local telemetry and its `Game.log`. It only changes game
  files when you press **SWITCH ON TELEMETRY** or **ADD KEYBOARD KEYS**, and
  backs them up first.
- The game doesn't send everything: no ammo counts, and no pitch or roll. The
  hologram's movement is worked out from your heading and speed, so it's an
  impression, not an exact copy.
- Some game builds (often PTU) don't send telemetry at all. The dash then says
  so.
- The app (`bin\SpoonerSystems.exe`) is built from `src\SpoonerSystems.cs`,
  which is here for anyone to read. The build line is at the top of that file.

## Found a bug? Have an idea?

Open the **Issues** tab on this page and choose **Bug report** or
**Suggestion**. For a bug, please attach a crash report, and a screenshot if
you can:

- **Settings > HELP AND UPDATES > SEND REPORT** sends the app's logs, your settings and your game
  handle straight to Spooner Systems, into a private place only the developer
  can see (your Windows username is taken out first). After a crash the
  app also asks, once, whether to send one. Nothing is sent unless you choose to.
- **SAVE CRASH REPORT** in the same place (or **Save a crash report** in the tray
  icon's menu, if the app won't show) puts `SpoonerSystems-report-(date and time).zip`
  on your Desktop. It holds the app's logs, any crash files, and your settings
  and window files. This one stays on your PC: you attach it yourself.
- If the app won't start at all, the same files are in the app's `data` folder.
- **SEND GAME CRASH**, there too, is for when Star Citizen itself crashes. It sends
  the game's own crash notes (its log, its build and graphics details, and the
  Easy Anti-Cheat log), with your Windows username, account number and IP
  addresses taken out. Only when you press it.

## Remove it

Close it (taskbar button > **Close window**, or tray icon > **Quit**), then delete the folder. To switch the
game's telemetry off again, use the `USER.cfg.before-spooner-...` backup in
your game folder, or delete the lines marked "Spooner Systems" from `USER.cfg`.
