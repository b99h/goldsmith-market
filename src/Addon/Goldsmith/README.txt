Goldsmith 0.9.8 (formerly Gold Planner)

The addon folder is now called Goldsmith. If an old GoldPlanner folder is still in AddOns,
delete it once chat has said "moved your Gold Planner history into Goldsmith".
Type /gs (or /goldsmith) to open it. /gp no longer works.

Install
1. Close WoW Forever.
2. Unzip so the Goldsmith folder sits inside your Forever AddOns folder:
   World of Warcraft\_forever_\Interface\AddOns\Goldsmith
   (the folder must contain Goldsmith.toc directly, not another Goldsmith folder).
3. Start the game and make sure Goldsmith and Auctionator are ticked in the AddOns list.

First test
1. Type /gs check. Every line should say yes. Report any NO lines at github.com/b99h/goldsmith-market/issues.
2. Open each crafting profession window once. Chat says "saved N learned recipes".
3. Go to an auction house and run an Auctionator full scan, then close the AH.
4. Type /gs to open the Gold Plan: profitable crafts across all characters, best gold per minute first.
   Hover a row to see the item's own tooltip, then who crafts it and which reagents are on hand,
   on another character, or to buy.
   The tabs at the bottom switch between Gold Plan, Recipes to buy and This character.
   Right-click a row, type how many to craft, and press Enter. Everything you need to buy goes on
   an Auctionator shopping list, including mats for reagents you craft yourself, minus what that
   character already holds.
5. Type /gs chars to see every character and which professions still need syncing.
6. Log each alt in once and repeat step 2 for it.

The desk (new in 0.6.0)
Tooltips show profit, time and reagents per craft. Time per craft is an average that includes
a share of buying and setup, so one craft on its own takes a little longer.
Along the top, three plaques:
  Best craft today    your highest gold per hour. Click it to jump to that row.
  Market momentum     profit waiting from your top 10 crafts today, and how today's prices
                      compare with their 7 day median across your profitable crafts.
  Last scan           when prices were last saved and how many were recorded this week.
Each row has the item's icon, and Gold Plan and This character show a 7 day trend line
(green rising, red falling). Left-click a row to show its price history on the right:
a daily median line, the week median dashed, today's price, and a market note on whether
it's a good time to post. Right-click a row, or press Shopping list, for an Auctionator list.
Trend lines fill in as you scan on different days; "none yet" or "1 day" until then.
The market note goes by price, plus your own sales once they're tracked.

Your sales (new in 0.7.0)
Open a mailbox as usual. Goldsmith reads the auction house mail sitting in it: what sold, how
many and for how much, plus "Auction expired" and "Auction cancelled". It only reads. Nothing is
opened, taken or deleted for you, and each mail is counted once however often you look.
Mail you collected before installing 0.7.0 is gone, so tracking starts from what's in your inbox.
The right panel shows, for the last 30 days:
  Sold            units sold
  Avg sale, net   what each one brought in after the AH cut
  Sell rate       share of what you listed that sold (sold vs expired and cancelled)
  Sold per day    shows after 3 days of tracking
  Unsold          units that expired or were cancelled
  Real profit     your average net sale minus today's cost to make it
Once an item has 3 days of tracking and 3 finished auctions, its real sales per day replace the
"crafts per day" setting in the Gold Plan, so slow sellers stop looking better than they are.
Under 40% sold over 5 or more auctions adds "slow seller". Turn the sales rate off in Settings.
/gs sales lists your latest sales in chat.

Cooldowns tab (new in 0.9.8)
The Cooldowns tab (/gs cd) lists every cooldown on every character: when it's ready, the best
thing to make with it, and what that pays. Ready ones come first, best paying on top, then the
ones still waiting, soonest first. It covers the transmutes, Mooncloth, the Salt Shaker (once it's
in your bags and you have 250 Leatherworking) and Dedicated Study. Shared transmutes show as one
row per character, "Transmute (shared)". The timers come from the game; a length shows as
"assumed" until the game has said, and Goldsmith learns which transmutes really share a cooldown
the first time you open Alchemy after using one (/gs cd reset forgets that).
Short cooldowns like Iron to Gold (1 hour) are their own timer and are hidden unless you turn on
"Show short cooldowns". When a cooldown comes ready, chat says so once with a sound, and logging
in prints what's ready or close. Both can be turned off in Settings. /gs cd list prints the list.
Open each profession once after updating so Goldsmith can read the timers.

Cooldowns in the Gold Plan (new in 0.7.0)
Crafts with a cooldown count as one craft per character per cooldown instead of your daily
amount. The Notes column shows "cd ready" or "cd 1d 6h" until the next one is ready, and crafts
nobody can make right now drop to the bottom and out of the plaques. Shared transmutes go to the
best paying one on each character; the others say "cd shared".

Hiding (new in 0.7.0)
Select a craft and press Hide (bottom right of the panel). It leaves the Gold Plan, Recipes to buy
and This character. The Hidden tab lists everything you've hidden; right-click a row there, or
select it and press Unhide, to bring it back. /gs hidden opens that tab.

Recipes to buy (new in 0.4.0)
1. At an auction house, open /gs and press the "Recipes to buy" tab.
2. Press "Scan" (bottom left). It runs one search of the AH's Recipe category. Wait for "found N recipes for sale".
3. The list shows recipes for sale that one of your characters can learn right now, would craft at a profit,
   and how many crafts it takes to pay the recipe back. Recipes needing more skill are left out;
   tick "Show locked" next to Scan to see them too, marked "needs 225" and listed last.
   "skill ?" means the skill needed couldn't be read from the recipe, so check it before buying.
4. Right-click a row and type how many crafts: the list gets the recipe plus reagents for that many.
Only recipes that show (greyed out) in a profession window count, so open each profession once after updating.

Craft or buy (new in 0.4.0)
Each reagent is priced at the cheapest of the AH, a vendor, or crafting it yourself from your own recipes.
Hover a Gold Plan row: a reagent marked "craft (Name)" is cheaper to make on that character.

Search and filters (new in 0.5.0)
The bar along the top works in every view:
  Search box   type part of a name
  Who          click to step through characters, right-click to go back
  Profession   same, by profession
  Trusted prices only   hides anything marked new, no price, flooded or old price
Filters are remembered. The footer says "X of Y shown" while any are on.

Settings (a tab since 0.9.8)
Press the Settings tab or type /gs settings. Changes save as you make them: tick a box, or type a
number and press Enter or click away. A number that doesn't fit flashes red and goes back.
Hover any option to see what it does in the "About this option" box on the right. Reset to defaults asks first.
Clear filters resets the search bar. A few rarely needed numbers (effort minutes, cast time,
scans needed) are not on the tab; /gs set lists them and /gs set <name> <value> changes one.

Hide the small stuff (new in 0.9.8)
Settings can hide crafts that make less than a set profit, or less than a set gold per hour, from
the Gold Plan and This character. Cooldown crafts are never hidden this way. Price changes and
deals can skip items under a set price, or moves smaller than a set amount, so cheap items
bouncing between 60c and 90c stop crowding out the ones that matter. All start at 0 (off).
The footer says how many rows your limits are hiding.

If the game ever blocks Goldsmith
Chat prints "the game blocked <name>". Report that line at github.com/b99h/goldsmith-market/issues. /gs check also shows the last one.

Crafting assistant (new in 0.8.0)
Making a shopping list (right-click a row, or the Shopping list button) sets up a crafting job.
When you close the auction house, a small window opens with what's left to do:
  Learn the recipe     for a recipe you bought (right-click it in your bags)
  Get your materials   each reagent, with what's in your bags, what to take from the bank,
                       what to mail over from which alt, and anything still to buy
  Craft in this order  reagents you make yourself first (deepest first), then the craft itself,
                       noting which character makes each one and what gets mailed where
Each craft takes two clicks. The first click ("Open Engineering") opens that profession's window;
the same button then turns into "Craft 5", and the second click starts the crafts, capped at
what your bags can make. Blizzard only lets a craft start from the open profession window, which
is why it can't be one click. A reagent needed by two recipes (like Thorium Bars for both the
Trigger and the Shaker) is counted once against what's in your bags. A craft on another character shows "On Name" until you log
over; the window opens by itself when you log into a character with a part to play.
It counts your finished crafts and says when they're all done. Press Finish to clear the job;
a new shopping list replaces it. Turn off the automatic opening in Settings, and open it any time
with /gs craft or the Crafting assistant button. Mailing, buying and looting stay with you.

Commands
/gs          open or close the window
/gs plan     open the Gold Plan (all characters)
/gs here     open this character's list
/gs chars    characters, professions and sync status
/gs check    confirms the game and Auctionator functions exist
/gs record   save Auctionator's current prices right now
/gs sync     reread the open profession window
/gs recipes  open the Recipes to buy list
/gs scanrecipes  same as the Scan button (AH must be open)
/gs craft    open or close the crafting assistant
/gs hidden   open the Hidden tab
/gs sales    your latest sales in chat
/gs settings open settings
/gs cd       open the Cooldowns tab
/gs cd list  cooldowns in chat
/gs cd reset forget which transmutes share a cooldown
/gs set      list the hidden settings (/gs set <name> <value> changes one)

Notes column
new       fewer than 3 scans recorded for a reagent or the result, so the price may still swing
no price  no AH, vendor or crafting price for a reagent, or no AH price for the result
no item   the recipe makes no item, such as an enchant
flooded   today's price is more than 30% under its median
old price no scan recorded for this item in 2 days
resync    that profession hasn't been opened in 14 days
slow seller  under 40% of your listings sold, over 5 or more finished auctions
cd ready  a cooldown craft someone can make now ("cd 1d 6h" means next ready in that long)
cd shared another transmute is using this character's cooldown

How the Gold Plan ranks
Gold per min = profit each x crafts per day / minutes of effort.
Crafts per day is your real sales rate once tracked, otherwise the setting (5),
and for cooldown crafts the number of characters ready to make one.
Effort = 2 minutes to start, plus 1 per reagent you have to buy or craft first,
plus 3 if reagents sit on (or get crafted by) another character,
plus the real casting time: every craft, and every intermediate you craft for it.
Cast times come from the game. When it doesn't say, 5 seconds is assumed and the tooltip tells you.
Reagent counts update when you log a character in, so log alts in after moving mats around.
All of these numbers can be changed in Settings.


Optional: Goldsmith Helper market data (new in 0.9.0)
Goldsmith works exactly as before without this. The Goldsmith Helper is a separate small
Windows app ("Goldsmith Helper Setup.exe", with its own README). Every 30 minutes it reads your
whole Forever auction house from Blizzard's official data and writes it into a second addon
folder, AddOns\Goldsmith_Market. Goldsmith picks it up when you log in or /reload.
When the data is there and "Use Goldsmith Helper data" is 1 in Settings:
  Prices        Items you haven't scanned 3 times yet use the helper's two week price,
                so new crafts get a trusted price on day one. Your own Auctionator scans
                still win once you have them, and today's Auctionator price wins over the
                helper's snapshot.
  Crafts/day    Before your own sales build up, crafts per day comes from how many sell on
                the whole AH each day times your share (Settings, 25% to start).
  Notes         "hot seller" or "slow market" from how fast each item sells AH wide.
  Chart         Days you didn't scan borrow the helper's daily price.
  Deals tab     Reagents your recipes use, listed now at least 25% under their usual price.
                The usual price needs 3 days of history. Until then a deal compares with the
                middle of today's listings and is marked "today only" (the trusted filter
                hides those). Right-click or "Shop all deals" for one Auctionator list.
  Suffixes tab  Every suffix seen on the AH ("of the Sorcerer", "of Arcane Wrath"), how much
                more its items sell for than the item's overall price, and how many sell a day.
                Ranked by premium, so the best ones rise on their own. Nothing is pinned
                at first; right-click a suffix to pin it on top in gold, again to unpin.
                Only suffixes on 10 or more items show. The panel on the right charts the
                suffix's premium day by day, which fills in a point per day. Each suffix's
                name is learned once from one item and remembered, so the tab loads fast.
  At login      Chat lists your items whose price moved 20% or more since last time,
                and how many deals are up.
Sold per day is an estimate: a listing that vanishes before its time is up counts as sold,
and a cancelled listing looks the same. /gs market prints the data's age and the movers,
/gs deals and /gs suffixes open the tabs, and /gs check shows a helper line plus how many suffix names the game has given.
To stop using it, set "Use Goldsmith Helper data" to 0, or uninstall Goldsmith Helper from
Windows Settings, Apps, Installed apps.
