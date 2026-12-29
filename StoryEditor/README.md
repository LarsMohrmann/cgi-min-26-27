# Story editor

Tool for the stories of a walking simulator: people, conversations, events and hidden keys.
It is independent of the 3D engine. The result is one JSON file that a game can load.

| File | Content |
| --- | --- |
| `story.js` | The complete game logic without user interface. Port this file to use a story in a game. |
| `app.js`, `style.css`, `index.html` | The editor and the play view |
| `ai.js` | Prompts for the AI author and merging of its proposals |
| `store.js` | Saving (database of the claude.ai page, or `localStorage` when opened locally) |
| `sound.js` | Synthetic background sounds |
| `example-story.json` | Example story, can be imported |

Test the logic: `node story.test.js`

Open it locally: `python -m http.server 8765` and http://127.0.0.1:8765 (the AI author only works in claude.ai).

## Rules a game has to follow

- The progress is a set of keys. A condition `{ all, any, none }` holds if all keys of `all`, at least one of `any` and none of `none` are set.
- A person or event is in the world while its `when` holds. Events with `trigger: "auto"` start by themselves, all events happen once unless `repeat` is set.
- Talking to a person starts the first conversation in the list that fits. The speaker of the first line in `opening` starts.
- A `topic` can be chosen while its `when` holds. `label` is shown as the choice, `lines` are spoken, then `gives` / `removes` change the keys.
- Set automatically: `talked:<person>`, `asked:<person>/<conversation>/<topic>`, `open:` and `had:<person>/<conversation>`, `done:<event>`.
