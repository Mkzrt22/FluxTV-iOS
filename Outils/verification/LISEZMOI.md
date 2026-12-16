# Contrôle de compilation hors de Windows

`bash Outils/verification/verifier.sh` vérifie, sans Windows ni Visual Studio, que tout le code de l'app compile :

- chaque `.xaml` est bien formé et chaque `{StaticResource …}` existe ;
- chaque `x:Name`, gestionnaire d'événement (`Click="OnX"`…) et chemin `x:Bind` correspond au code ;
- tout le C# (Core, Services, UI, Views, App) compile contre les API Windows 10 1809 (17763), Win2D et
  FFmpegInteropX (lecture des films et épisodes ; seules leurs métadonnées sont téléchargées depuis nuget.org).

Prérequis : .NET 8 (`apt-get install -y dotnet-sdk-8.0` sur Ubuntu), `python3`, `curl`.
La vraie compilation (.NET Native, paquet, installation, captures, tests) reste celle de la CI Windows
(`.github/workflows/xbox.yml`), lancée à chaque envoi sur la branche `xbox`.

Tests du cœur : `cd Tests && dotnet run -c Release`.
