# D3SKPASTE — kit de marque

Famille D3SK (th3t). Copier-coller Jira : un clic droit, le tableau arrive tel quel dans Outlook et Teams.
Guide complet : la page « Logo D3SKPASTE » du projet de logos.

## Logo
Le wordmark `D3SKPASTE` est en Archivo 800, en capitales, avec un tracking de −5 %. Il est **converti en courbes** : aucune police n'est requise.

Le symbole `/☰` est le slash −16° de la famille, suivi d'un petit tableau incliné : une ligne d'en-tête, puis deux lignes de deux cellules. Même hauteur (85 u) et même arrondi (3 u) que les autres symboles de la famille.

## Fichiers
- `d3skpaste-couleur-fond-sombre.svg` / `-fond-clair.svg` / `-noir.svg` / `-blanc.svg` / `-monochrome-violet.svg`
- `d3skpaste-icone.svg` (et `-sombre`, `-blanc`) : icône d'app, 100×100, rx 24
- `d3skpaste-icone-petit.svg` : sous 48 px, le tableau seul
- `d3skpaste-icone-store-128.svg`, `png/icone-store-128px.png` : icône du Chrome Web Store (96 px de dessin, 16 px de marge)
- `symbole-seul.svg`
- `png/` : les logos en 800 et 2400 px, les icônes de 16 à 1024 px

Calques nommés : `fond`, `wordmark`, `symbole`, `badge`.

## Couleurs
- Violet D3SKPASTE `#9B6BFF` : symbole sur fond sombre, fond des icônes
- Violet foncé `#6D3FE0` : symbole sur fond clair
- Violet encre `#5129B8` : version monochrome
- Charbon `#121216`, blanc cassé `#F4F4F7`

## Dans le code
Les icônes de l'app (`packaging/icons/`) et celles de l'extension (`extension/public/icons/`) sont dessinées par `tools/IconBuilder`, avec la même géométrie. Pour les régénérer :
`dotnet run --project tools/IconBuilder -- <racine du dépôt>`

Les autres emplacements du logo :
- l'en-tête des pages : `web/src/components/Logo.tsx`
- le favicon : `web/public/favicon.svg`
- la page d'options de l'extension : son icône de 48 px
