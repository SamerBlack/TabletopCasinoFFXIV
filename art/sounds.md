# Table sounds

The 34 WAVs in `TabletopCasino/Sounds/` were made with ChatGPT Sound. Build the plugin to copy them into its `Sounds` folder. The original generated sounds serve as fallbacks if a recording is missing or unreadable.

Blackjack uses four slides, three flips and a private two-note turn cue. Sliding and flipping follow the card animation. Only the player offered a choice hears the two notes, once when play passes to them. The eight recordings were balanced together, so the loader limits their gain to keep the slides and bell soft.

The plugin picks randomly from each numbered group, excluding its most recent take. It plays the recordings at their original speed. The eight-second `ball-roll.wav` (take 06) loops from the first sample to the last, so any replacement needs a seamless join. It plays from release until the ball leaves the rim, then the deflector ticks, pocket bounces and final landing follow the animation.

Put this before every request:

> Generate one sound effect. A single isolated sound, recorded close with a studio microphone in a quiet, carpeted, private casino room: warm, dry, realistic, natural dynamics. No music, no voices, no crowd, no slot machines, no hum or background noise, no cinematic whoosh, no reverb tail. It starts at once and ends in silence.

| File | Length | Description |
|---|---|---|
| `chip-on-cloth-1` to `-3` | 0.5 s | One heavy 14 gram clay casino chip placed flat by hand on thick wool felt stretched over a padded wooden table. A soft, low, muted thud with only a faint ceramic tick on top. Gentle and confident, not dropped. |
| `chip-on-chip-1` to `-4` | 0.5 s | One heavy clay casino chip set down on top of a short stack of the same chips. A crisp, dense, dry ceramic click, then one or two tiny, quicker settling taps as it comes to lie flat. Not metallic, not plastic, not a coin. |
| `chip-up-1` to `-3` | 0.5 s | Two clay casino chips lifted off a felt table by fingertips: a very short, soft brush of fabric, then a light ceramic clink as the chips touch in the hand. |
| `sweep-1`, `sweep-2` | 1.3 s | A roulette dealer sweeps a loose pile of about twenty clay chips across felt with a wooden rake: a smooth fabric slide with many small ceramic chips clattering and tumbling together, busiest in the middle, then gathering into a heap and stopping. |
| `payout-1`, `payout-2` | 1.3 s | A dealer pays a winning bet: a stack of eight clay chips cut down quickly and evenly onto felt, a fast rhythmic run of ceramic clicks, then the full stack slid forward over the cloth and stopping with one soft click. |
| `win` | 1.5 s | A small, elegant win chime: four soft notes rising quickly on a celesta and a small glass bell, warm and refined like an expensive private casino. Not a slot machine jingle, not a video game coin. It fades out naturally. |
| `bell` | 2 s | One single tap on a small polished brass desk bell, calm and clear, with a warm ring that fades away. It is a dealer's signal for last bets. One ring only. |
| `knock` | 0.6 s | Two polite, soft knocks of a knuckle on thick polished wood, evenly spaced. |
| `ball-roll` | 8 s | The small hard white ball of a roulette wheel rolling steadily and fast around the polished wooden rim: a smooth, continuous, hollow, whirring wood roll with a fine grainy texture and a slight pulse on every turn. Constant speed and constant loudness from the first moment to the last. The ball never slows, never drops, never bounces and never clicks. This one is a steady loop, so it doesn't end in silence. |
| `ball-tick-1` to `-3` | 0.5 s | A small hard roulette ball glances off a metal diamond on the slope of a wooden roulette wheel. One bright, tiny, hard tick with a very short metallic ring. |
| `ball-bounce-1` to `-4` | 0.5 s | A small hard roulette ball lands once on the thin metal walls between the pockets of a roulette wheel: a sharp, woody, hollow clack, then three or four tiny, fast rattling ticks as it skips over the walls. One landing only. |
| `ball-rest` | 0.6 s | A small hard roulette ball drops into its pocket and stops: a short wooden clack, two or three quick, ever smaller rattles between the pocket walls, then still. |
| `card-slide-1` to `-4` | 0.5 s | One new, linen-finished casino playing card pulled out of a dealing shoe and slid over thick wool felt: a short, crisp, papery hiss that ends softly as the card stops. No snap. |
| `card-flip-1` to `-3` | 0.5 s | One stiff casino playing card turned over and laid flat on felt: a light, quick paper snap, then a soft, dry pat. |
| `your-turn` | 1.2 s | Two soft, friendly notes on a small glass bell, the second higher than the first: a gentle, elegant hint that it is your turn. Not an alarm, not a phone notification. |
