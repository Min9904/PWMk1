# Changelog

## 0.48.3 (2026-12-31)

- After a hit the PW-Mk.I is invincible for 1 second, so a lasting beam or a burst no longer takes most of its health at once. Gun and CIWS rounds are not affected

## 0.48.2 (2026-12-31)

- The Weapon Reference shows what the instant kill weapons really do: Damage 999999 and the true blast radius for Super Rail Beam, Calamity, EUFB and Blame Monarch

## 0.48.1 (2026-12-31)

- The weapon texts in the game say which weapons kill at once, and how far: Super Rail Beam 5 nm, Calamity 2 nm, EUFB and Blame Monarch 10.8 nm. Hull strength, armor and shields do not help against these

## 0.48.0 (2026-12-31)

AI
- Set your own PW-Mk.I to Weapons Free and the AI flies it. Weapons Tight or Hold gives it back. You can still order any weapon yourself meanwhile
- The AI is a real pilot now: it comes in close, passes over its target, breaks away and returns from another side. It gets on the tail of aircraft and brakes hard when somebody sits behind it. Missiles, shells and railgun slugs it dodges at the last moment
- It picks other PW-Mk.Is first, then whoever shoots at it, then whatever could. It judges units by the weapons they carry, so units from other mods work too
- It uses missiles and railguns only: BML-U, STDM, Rail Beam and Railgun Spheres. No nose guns any more
- Its BML-U cooldown depends on its health: one minute unhurt, 10 seconds when nearly dead (it was always 5 minutes)
- Every enemy unit now fires everything it has at your PW-Mk.I, units from other mods too. Your own units and allies shoot as usual

Weapons
- Rail Beam: the six slugs of a burst come twice as fast
- Rail Beam and Railgun Spheres: 600 damage a slug instead of 3000. One burst still sinks a cruiser or a carrier
- Rail Beam and Railgun Spheres hit ships all along the hull, no longer only in the middle. Up to nine slugs of a set of spheres count against one ship (it was one)
- With fewer than nine targets about, Rail Beam and Railgun Spheres fan their slugs out round an aircraft instead of sending all at one point
- BML-U, Rail Beam and Railgun Spheres go for ships, aircraft and land targets first, with at least half of the salvo. Missiles in the air get what is left
- BML-U: turns less hard against aircraft (35 g instead of 400), so a last moment dodge can beat it
- CIWS: twice the range (1.6 nm), twice the rate of fire, faster rounds that bend after their missile

Other
- The hits a PW-Mk.I can still take stand behind its name: PW-Mk.I [15/15]
- Fixed: weapons did not reload while the aircraft was not flying, on a deck for example
- Less lag with a BML-U salvo in the air

## 0.47.1 (2026-12-31)

- Removed: the Fleet of Fog changes of 0.47.0, they were not meant for this mod

## 0.47.0 (2026-12-31)

- Calamity: the missiles start at least 50 nm away from their targets, and their radars are on all the way
- Fleet of Fog ships (the mod Fog Yamato) go all out against the PW-Mk.I: salvo after salvo of missiles, and every gun they have, main guns too

## 0.46.1 (2026-12-31)

- Fixed: "abnormal mesh bounds" errors after a nuclear explosion with Sensor View on

## 0.46.0 (2026-12-30)

- went insane

## 0.45.1 (2026-12-30)

- Fixed: the reload timers on the weapon bar were drawn over each other again and again (since 0.45.0)
- Fixed: railgun slugs flew on through hills and the sea floor. They now explode where they meet the ground or the water, and go under water only when a submarine is in their path
- Rail Beam and Railgun Spheres choose targets that no hill hides first. The target you order is always shot at

## 0.45.0 (2026-12-30)

- New in the weapon list: Teleport. One click puts the PW-Mk.I at its next waypoint. No cooldown, unlimited, never used by the AI

## 0.44.0 (2026-12-30)

- Everything the PW-Mk.I detects is identified at once, type and side, and its crew needs no time to process a contact
- Railgun Spheres reach 44 nm as well (was 14.7) and take enemies before neutrals
- Descriptions of all weapons brought up to date

## 0.43.0 (2026-12-30)

- Rail Beam and Super Rail Beam reach 44 nm (was 14.7)

## 0.42.0 (2026-12-30)

- Calamity: at least one missile for every enemy within 10 nm of the target, nearest first (up to 36), neutrals last
- Its missiles come in from 25 nm away (was 11 nm)

## 0.41.0 (2026-12-30)

- BML-U: at least one missile for every enemy within 10 nm of the target, wherever the nose points, and each missile stays with its own target. Before, most of them ended up on the biggest ship

## 0.40.0 (2026-12-30)

- Every weapon but the CIWS can be fired at submerged submarines. Beams go through the water, shells and missiles go off on the surface above the submarine and hurt it at any depth
- EUFB destroys submarines at any depth within its 20 km. Before, a deep one was not harmed

## 0.39.0 (2026-12-30)

- Ordering an EUFB, Calamity, STDM or Railgun Spheres no longer flies or turns the aircraft: they fire in any direction while you keep your course. Only the nose guns and the BML-U still point the nose
- Fixed: Railgun Spheres were let go at targets far out of their reach (14.7 nm) and fired at nothing. The order now waits until the target is in reach, and if it is gone before they fire, they fire at the place where it was
- Rail Beam, Super Rail Beam and Railgun Spheres fire once per order. They kept the order and fired again after every reload until the target was dead

## 0.38.0 (2026-12-30)

- Railgun slugs show on the tactical display and on Sensor View's map
- Climbs and descends steeply, nose up or down as far as 60 degrees, and levels off at the ordered height. Before, it drifted there on the way to its waypoint

## 0.37.0 (2026-12-30)

- BML-U: its radar is on from launch to hit and sees its target past the horizon. Ships can hear it coming that early, too

## 0.36.0 (2026-12-30)

- Every Calamity missile that hits destroys everything within 2 nm (was 285 m)

## 0.35.0 (2026-12-30)

- EUFB destroys everything within 20 km (was 6 km)
- Super Rail Beam destroys everything within 5 nm of its explosion (was 2 km)

## 0.34.0 (2026-12-30)

- The sonar finds ships too, not only submarines
- Passive sonar: hears ships, submarines and torpedoes at any distance, without a ping

## 0.33.2 (2026-12-30)

- Fixed: repeated exceptions when it took off from a helicopter pad or a ramp

## 0.33.1 (2026-12-30)

- Arming and launching it costs the ship or base no ammunition. Before, one launch needed more than most ships hold

## 0.33.0 (2026-12-30)

- It can be based on, fly from and land on anything with a flight deck: airfields, every carrier and every ship with a helicopter pad, in the campaign too. Without a runway it takes off and lands vertically
- Unlimited fuel

## 0.32.0 (2026-12-29)

First version for the public.

- PW-Mk.I with 45 mm nose guns, STDM, BML-U, Rail Beam, Super Rail Beam, Railgun Spheres, Calamity, EUFB, two CIWS and a sonar
- Supermanoeuvre against missiles, moving control surfaces, landing gear, pink afterburners
- Flown by the computer it goes for the nearest target and fires what is ready, but never the EUFB, the Super Rail Beam or the Calamity
- Five missions
- Effects also show in Sensor View, if you have it
