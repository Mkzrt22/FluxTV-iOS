# Pack Soutien sur iPhone, iPad et Apple TV

Achat intégré facultatif, **payé une seule fois** : en remerciement, il débloque le **thème Or** et le **badge
Soutien** (petit cœur sur le logo de l'accueil). Toutes les fonctions restent gratuites. C'est le même pack que
sur Xbox, avec les mêmes couleurs, mais c'est un achat à part : Microsoft et Apple ne partagent pas leurs achats.

Le code est prêt. **Tant que l'achat n'existe pas chez Apple, l'app n'en parle pas** : la rubrique « Soutenir
FluxTV » n'apparaît dans les réglages que lorsque l'App Store donne un prix.

## 1. À savoir avant de te lancer

- **Contrat, banque et impôts.** Apple demande de signer le contrat « Apps payantes » et de donner tes
  coordonnées bancaires et fiscales, même pour un seul achat à 1,99 €. Seul le titulaire du compte peut le faire.
- **Statut de commerçant dans l'Union européenne.** Apple cite les achats intégrés parmi les signes qu'un
  développeur est « commerçant ». Dans ce cas, une adresse (ou une boîte postale, avec un justificatif), un
  téléphone et un e-mail s'affichent sur la fiche de l'app dans l'Union européenne. C'est à toi de juger ta
  situation ; si tu hésites, demande à un comptable ou à l'administration.
- **Commission d'Apple** : 15 % avec le programme pour petites entreprises (App Store Small Business Program). Il
  faut s'y inscrire, une fois le contrat signé.
- **Rien ne presse** : la 1.3 peut sortir sans le pack. Il viendrait avec la version suivante, car Apple veut que le
  premier achat intégré soit envoyé en même temps qu'une nouvelle version de l'app.

Sources :
[statut de commerçant](https://developer.apple.com/help/app-store-connect/manage-compliance-information/manage-european-union-digital-services-act-trader-requirements/),
[contrats](https://developer.apple.com/help/app-store-connect/manage-agreements/sign-and-update-agreements/),
[programme à 15 %](https://developer.apple.com/app-store/small-business-program/),
[premier achat intégré](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-in-app-purchase/).

## 2. Créer l'achat dans App Store Connect

1. https://appstoreconnect.apple.com › la rubrique des contrats, de la banque et des impôts (« Business ») : accepter le contrat
   **Apps payantes**, puis remplir la banque et les impôts. Attendre l'état « Actif ».
2. **Apps** › FluxTV › **Monétisation** › **Achats intégrés** › « + » :
   - Type : **Non consommable** ;
   - Nom de référence : `Pack Soutien` ;
   - Identifiant du produit : `bzh.fluxtv.player.packsoutien` (**exactement**, c'est celui de l'app ; il ne peut plus
     être changé ensuite).
3. **Disponibilité** : tous les pays où l'app est proposée.
4. **Prix** : 1,99 € (comme sur Xbox). Apple calcule les prix des autres pays.
5. **Partage familial** : au choix. Une fois activé, il ne peut plus être retiré.
6. **Localisations** (nom : 30 caractères au plus ; description : 45 au plus) :

   | Langue | Nom | Description |
   |---|---|---|
   | Français | `Pack Soutien` | `Thème Or et badge Soutien, pour toujours` |
   | Anglais (États-Unis) | `Supporter Pack` | `Gold theme and Supporter badge, forever` |
   | Portugais (Brésil) | `Pacote de Apoio` | `Tema Dourado e selo Apoiador, para sempre` |

7. **Informations pour la vérification** : la capture `Captures/pack-soutien-apple.jpg` (rangée à côté
   de cette notice) et cette note :

   ```
   Optional one-time purchase. It unlocks a gold color theme and a small Supporter badge as a thank-you. All playback features stay free. Path: Settings > "Support FluxTV" > "Supporter Pack". "Restore my purchase" is just below.
   ```

L'achat est commun à l'iPhone, à l'iPad et à l'Apple TV : il n'y a qu'un achat à créer.

## 3. L'essayer sans payer

Dans **TestFlight**, les achats passent par la boutique d'essai d'Apple : rien n'est débité. Dès que le contrat est
actif et que l'achat est enregistré, la rubrique « Soutenir FluxTV » apparaît dans les réglages (parfois
après un peu d'attente). À vérifier : l'achat, le thème Or, le badge, puis « Restaurer mon achat » sur un autre appareil.

## 4. L'envoyer

1. Page de la nouvelle version (iOS) › **Achats intégrés et abonnements** › choisir `Pack Soutien`.
2. **Remarques pour la vérification** : ajouter la partie « Pack Soutien » de `Notes-validation.md`.
3. **Description** de la fiche, à la fin (les trois langues) :
   - `Pack Soutien, facultatif : un achat unique pour aider FluxTV. En remerciement, le thème Or et le badge Soutien. Toutes les fonctions restent gratuites.`
   - `Optional Supporter Pack: a one-time purchase to support FluxTV. As a thank-you, the Gold theme and the Supporter badge. Every feature stays free.`
   - `Pacote de Apoio, opcional: uma compra única para apoiar o FluxTV. Como agradecimento, o tema Dourado e o selo Apoiador. Todas as funções continuam gratuitas.`
4. **Confidentialité de l'app** : rien à changer, « Données non collectées ». C'est Apple qui vend et qui encaisse.
5. **Ajouter pour vérification** › **Soumettre**.

Le jour de la sortie, ajouter à la page de confidentialité du site : « Le Pack Soutien, facultatif, est vendu par
Apple : FluxTV ne voit ni votre nom, ni votre moyen de paiement. »
