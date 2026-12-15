TimeLight Bounce 1.1.3 [MeitouClient Only]
==========================================

Real-time 120 Hz soft-body breast, glute, subtle male chest pec, and
opt-in male anatomy physics (OFF by default; works with third-party
anatomical male body mods) for Kenshi on MeitouClient (0.24.x through 0.30.x).

Does NOT work on stock Kenshi or RE_Kenshi. Active beta/WIP built with
AI-assisted tooling (open-source GPL-3.0). Report bugs on the official
MeitouClient Modding Discord: https://discord.gg/uz6HxCxSWx

Install
-------
1. Extract the TimeLightBounce folder into your Kenshi mods folder so that
   mods/TimeLightBounce/meitou.json exists.
2. Enable TimeLight Bounce in the MeitouClient launcher.

Configuration
-------------
- In-game menu: Settings > Mods > TimeLight Bounce (saves automatically to bounce_config.json)
- DevConsole:   bounce status | on | off | preset <subtle|realistic|lively|anime>
                bounce boob <0..3> | ass <0..3> | pec <0..2.5>
                bounce boobsize <0.55..2.4> | asssize <0.55..2.4> | gravity <0..2.5>
                bounce stiffness <10..40> | damping <0.14..0.9>
                bounce armor <on|off> | ragdoll <on|off> | hivers <on|off>
                bounce malepart <on|off> | wetnoodle <on|off> | malepartgain <0..3> | malepartsize <0.6..2.2>
                bounce save | inspect
- File config:  Copy bounce_config.example.json to bounce_config.json and edit any value.
- Distance cutoff: min_pixels defaults to 28. Set it to 0 to disable the cutoff.
- Hard disable: Place an empty file named "off" inside the TimeLightBounce folder.

Source & License
----------------
GPL-3.0-or-later. Full source code: https://github.com/pizzy00/timelight-bounce
The compiled DLL is named Meitou.Tests.dll so MeitouClient grants internal renderer access.
No Kenshi game assets are shipped with this mod.
