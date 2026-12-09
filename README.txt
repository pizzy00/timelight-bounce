TimeLight Bounce 1.0.1
======================

Real-time 120 Hz soft-body breast, glute, subtle male chest pec, and flowing long-hair
physics for Kenshi on MeitouClient (0.24.x, 0.25.x, 0.26.x, and 0.27.x).

Does NOT work on stock Kenshi or RE_Kenshi.

Install
-------
1. Extract the TimeLightBounce folder into your Kenshi mods folder so that
   mods/TimeLightBounce/meitou.json exists.
2. Enable TimeLight Bounce in the MeitouClient launcher.

Configuration
-------------
- In-game menu: Settings > Mods > TimeLight Bounce (saves automatically to bounce_config.json)
- DevConsole:   bounce status | on | off | preset <subtle|realistic|lively|anime>
                bounce boob <0..3> | ass <0..3> | pec <0..2.5> | hair <0..3> | wind <0..3>
                bounce boobsize <0.55..2.4> | asssize <0.55..2.4> | gravity <0..2.5>
                bounce stiffness <10..40> | damping <0.14..0.9>
                bounce armor <on|off> | ragdoll <on|off> | hivers <on|off> | save | inspect
- File config:  Copy bounce_config.example.json to bounce_config.json and edit any value.
- Hard disable: Place an empty file named "off" inside the TimeLightBounce folder.

Source & License
----------------
GPL-3.0-or-later. Full source code: https://github.com/pizzy00/timelight-bounce
The compiled DLL is named Meitou.Tests.dll so MeitouClient grants internal renderer access.
No Kenshi game assets are shipped with this mod.
