# PW-Mk.I for Sea Power

![The PW-Mk.I](thumbnail.jpg)

**[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3865799242)** · [Changelog](CHANGELOG.md) · [License](LICENSE)

*"They used to call me obsessed. Now, they call me their solution."*

This is my jet, the PW-Mk.I. You may borrow it, mercenary. *"Every safety's coming off, no second chances."*

![The EUFB behind a cruiser](pictures/5-eufb.jpg)

## What you get to break

- **45 mm Cordium** - the nose guns. *"Keep it simple, they're not worth the effort."*
- **STDM** - fires in any direction, turns at 240 G and keeps turning round after a miss. *"Come back here, you've made this personal."*
- **BML-U** - 82 missiles in under a second. *"Do you even understand what you're doing?!"* You do not have to. That is the point of 82.
- **Rail Beam** - six slugs per trigger pull. I fired hundreds at Monarch. *"He got lucky."*
- **Super Rail Beam** - five times bigger. *"Come on, come in for that kill, you dog!"* Nobody within 2 km has managed it yet.
- **Railgun Spheres** - nine spheres, 45 beams. *"No distractions, no wingmen."* Especially no wingmen. It hits them too.
- **Calamity** - 36 cruise missiles from three sides, and the sky turns red. *"This is for the good of the world!"*
- **EUFB** - a small nuke. *"The earth will turn over a thousand times before your body is dug up."* I did the maths.
- **20 mm APDS** - shoots down what you send at me. *"Predictable."*
- **Radar and sonar** - one gigawatt each, on a jet. They see everything, all round. *"You can't run, you can't hide."* Neither can I. Everyone hears it.

## Before you take off

- It dodges incoming missiles by itself, at the last moment.
- It takes 15 hits to shoot down. When it goes down, it explodes like the EUFB.
- It has working landing gear. It can land on a carrier if the mission lists the PW-Mk.I in that carrier's air wing.

## In-game AI

- A PW-Mk.I flown by the AI goes for the nearest target and fires whatever is ready.
- The AI cannot use the nuke (EUFB), the Super Rail Beam or the Calamity. Those are yours only.

## AI Disclosure

- Code, landing gear, bomb model, parts of the textures and this text: made with AI (Claude)
- Sounds: made with AI (ChatGPT, OpenAI Sound) and with scripts so it will not sound like from Project Wingman
- Pictures: real screenshots from the game, not generated.

## Nothing ripped

- No models, textures or other files were taken out of Project Wingman. The aircraft is sculpted and edited from a 3D print model.
- Some weapon sounds were rebuilt from gameplay videos.
- The two missiles use Sea Power's own models.

## Credits

- 3D print model: PetethePyro01 https://www.thingiverse.com/thing:5467164, changed
- Nuclear explosion effect: from [Euromod](https://steamcommunity.com/sharedfiles/filedetails/?id=3784474738), changed. You do not need Euromod to play.

## Setup

### From the Steam Workshop

1. Subscribe to [Keel](https://steamcommunity.com/sharedfiles/filedetails/?id=3835527459) and [PW-Mk.I](https://steamcommunity.com/sharedfiles/filedetails/?id=3865799242).
2. Set up Keel once, with the game closed: run `KeelSetup.exe` in Keel's folder, `steamapps/workshop/content/1286220/3835527459`.
3. Start the game, open **Mods**, tick Keel and PW-Mk1, and restart the game.
4. Play one of the PW-Mk1 missions, or place the PW-Mk.I in the mission editor. It is with the American aircraft.

### From GitHub

1. **Code**, then **Download ZIP**.
2. Put the contents into a new folder `Sea Power/Sea Power_Data/StreamingAssets/PWMk1`, so that `_info.ini` lies directly in it.
3. Go on with step 2 above. Do not have this and the Workshop version switched on together.

### Building the code

You need the .NET 8 SDK, the game with Keel set up, and Sensor View in `StreamingAssets/SensorView` (only to build; players do not need it).

```
dotnet build source -c Release -p:GameRoot="C:/Program Files (x86)/Steam/steamapps/common/Sea Power/"
```

The slash at the end belongs there. `PWMk1.dll` comes out in `build/`; copy it over the one in the mod's folder with the game closed.

## More pictures

![bmlu](pictures/1-bmlu.jpg)

![rail beam](pictures/2-rail-beam.jpg)

![railgun spheres](pictures/3-railgun-spheres.jpg)

![calamity](pictures/4-calamity.jpg)

![stdm](pictures/6-stdm.jpg)

![super rail beam](pictures/7-super-rail-beam.jpg)

![carrier deck](pictures/8-carrier-deck.jpg)

![red world](pictures/9-red-world.jpg)

## License

[MIT](LICENSE) for the code and everything else in here that is mine. Not mine, and under their owners' terms:

- the 3D print model the aircraft is based on, by PetethePyro01: [Thingiverse 5467164](https://www.thingiverse.com/thing:5467164), under the license on that page
- the nuclear explosion effect in `effects/`: Euromod
- the pilot, the AIM-9L on the aircraft and the ini files the units are based on: Sea Power, Triassic Games
- names, characters, quotes and the gameplay audio that some weapon sounds were rebuilt from: Project Wingman, Sector D2. This is a fan work and not connected to them
