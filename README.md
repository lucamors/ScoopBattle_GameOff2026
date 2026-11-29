# Scoop Battle

Game submission for [Game Off 2026](https://itch.io/jam/game-off-2026).

## Requirements

- **Unity 6000.3.9f1** (Unity 6.3). Other 6000.3.x versions should work too.
- **[DOTween](https://assetstore.unity.com/packages/tools/animation/dotween-hotween-v2-27676)** (the free version is enough, Pro also works). **Required**: the game scripts use `DG.Tweening` and won't compile without it.

DOTween is a third-party Asset Store package, so it is **not included** in this repository. All the other dependencies are Unity packages that the Package Manager downloads on its own.

## Setup

1. Clone the repository and open the folder with Unity Hub.
2. Unity will report compile errors and offer Safe Mode. **Ignore it** (or exit Safe Mode): the errors are expected until DOTween is imported.
3. Import **DOTween** from the Package Manager (*My Assets*). Keep its default location, `Assets/Plugins/Demigiant/`.
4. Open *Tools > Demigiant > DOTween Utility Panel* and click **Setup DOTween...**, then **Apply**. This generates `Assets/Resources/DOTweenSettings.asset`.
5. Open `Assets/Scenes/Start.unity` and press Play.

## Online and offline

The game matches you against cones uploaded by other players through a [Supabase](https://supabase.com) backend. The client only has the publishable key, and access is enforced by the database's row-level security.

To play or test without the network, use local bots:

- **Editor:** *ScoopBattle > Online > Offline Mode (testing)*
- **Desktop build:** launch with `-offline`
- **Any build:** add `SCOOP_FORCE_OFFLINE` to *Player Settings > Scripting Define Symbols*. The Standalone target already has it.

## Project layout

| Path | Contents |
|---|---|
| `Assets/Scripts/Core` | Game rules: battle, shop and data (`ScoopBattle.Core`) |
| `Assets/Scripts/Game` | Scenes, UI, battle presentation, online client (`ScoopBattle.Game`) |
| `Assets/Editor` | Balancing tools (*ScoopBattle > Balance*) and the offline toggle |
| `Assets/Data` | Config, scoop and other data assets |

## Credits

Made in one month for [GitHub Game Off 2026](https://itch.io/jam/game-off-2026).

- [Matteo Cordioli](https://matteocordioli.itch.io/)
- [Luca Morselli](https://lucamors.itch.io/)

Third-party:

- [Press Start 2P](https://fonts.google.com/specimen/Press+Start+2P) by CodeMan38 and [Pixelify Sans](https://github.com/eifetx/Pixelify-Sans) by Stefie Justprince, under the [SIL Open Font License 1.1](https://openfontlicense.org) (see the `OFL.txt` files in `Assets/Fonts`)
- [DOTween](https://dotween.demigiant.com) by Demigiant (not included, see [Requirements](#requirements))
- Built with [Unity](https://unity.com) and [Supabase](https://supabase.com)
