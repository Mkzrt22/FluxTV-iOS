using System;
using System.Collections.Generic;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>
    /// Pays (à défaut la langue ou la région) annoncés par le préfixe des noms : « FR| TF1 » → « FR », « EN| … » → « en »,
    /// « AF| … » → « AFR » (voir <see cref="TextTools.Country"/>).
    /// </summary>
    public static class Countries
    {
        /// <summary>Ce qui ne précise pas de pays.</summary>
        public const string None = "";
        const string Africa = "AFR";

        /// <summary>Pays d'une chaîne : celui de son nom, sinon celui de sa catégorie.</summary>
        public static string Of(LiveChannel channel, Category category) => channel.Country ?? category?.Country ?? None;

        public static string Of(Category category) => category.Country ?? None;

        /// <summary>« France », « Anglais », « Afrique », « Sans pays précisé », dans la langue de l'app.</summary>
        public static string Name(string code)
        {
            if (string.IsNullOrEmpty(code)) return Tr.T("Sans pays précisé", "No country given");
            if (code == Africa) return Tr.T("Afrique", "Africa");
            if (Names.Value.TryGetValue(code, out var n)) return Tr.T(n.Fr, n.En, n.Pt);
            return Languages.Name(code) ?? code;
        }

        /// <summary>Pays gardés, en une ligne : « Tous les pays », « France », « France et 2 autres ».</summary>
        public static string Summary(IReadOnlyCollection<string> kept)
        {
            if (kept.Count == 0) return Tr.T("Tous les pays", "All countries");
            // Un vrai pays d'abord : « Sans pays précisé » ne dit rien
            var first = kept.OrderBy(c => c.Length == 0).ThenBy(c => TextTools.Fold(Name(c)), StringComparer.Ordinal).First();
            var name = Name(first);
            var more = kept.Count - 1;
            return more == 0 ? name
                : Tr.T(name + " et " + more + (more == 1 ? " autre" : " autres"), name + " and " + more + " more", name + " e mais " + more);
        }

        /// <summary>Ce qu'un pays compte dans les listes.</summary>
        public sealed class Count
        {
            public string Code;
            public int Channels;
            /// <summary>Catégories de films et de séries.</summary>
            public int Categories;
        }

        /// <summary>
        /// Pays trouvés, du plus fourni au moins fourni ; ce qui n'en précise pas vient à la fin. À donner sans les contenus
        /// masqués : un pays qu'on ne verrait pas n'est pas proposé.
        /// </summary>
        public static List<Count> Detect(ShownLive live, IEnumerable<Category> movies, IEnumerable<Category> series)
        {
            var found = new Dictionary<string, Count>(StringComparer.Ordinal);
            Count At(string code) => found.TryGetValue(code, out var c) ? c : found[code] = new Count { Code = code };
            foreach (var ch in live.Channels) At(Of(ch, live.CategoryOf(ch))).Channels++;
            foreach (var c in movies.Concat(series)) At(Of(c)).Categories++;
            return found.Values.OrderBy(c => c.Code.Length == 0).ThenByDescending(c => c.Channels).ThenByDescending(c => c.Categories)
                               .ThenBy(c => c.Code, StringComparer.Ordinal).ToList();
        }

        static readonly Lazy<Dictionary<string, (string Fr, string En, string Pt)>> Names = new Lazy<Dictionary<string, (string Fr, string En, string Pt)>>(() =>
            Table.Split(';').Select(line => line.Split('|')).ToDictionary(n => n[0], n => (n[1], n[2], n[3]), StringComparer.Ordinal));

        /// <summary>Code ISO, puis nom en français, en anglais et en portugais du Brésil (Unicode CLDR).</summary>
        const string Table =
            "AD|Andorre|Andorra|Andorra;AE|Émirats arabes unis|United Arab Emirates|Emirados Árabes Unidos;AF|Afghanistan|Afghanistan|Afeganistão;" +
            "AG|Antigua-et-Barbuda|Antigua & Barbuda|Antígua e Barbuda;AI|Anguilla|Anguilla|Anguila;AL|Albanie|Albania|Albânia;" +
            "AM|Arménie|Armenia|Armênia;AO|Angola|Angola|Angola;AQ|Antarctique|Antarctica|Antártida;AR|Argentine|Argentina|Argentina;" +
            "AS|Samoa américaines|American Samoa|Samoa Americana;AT|Autriche|Austria|Áustria;AU|Australie|Australia|Austrália;" +
            "AW|Aruba|Aruba|Aruba;AX|Îles Åland|Åland Islands|Ilhas Aland;AZ|Azerbaïdjan|Azerbaijan|Azerbaijão;" +
            "BA|Bosnie-Herzégovine|Bosnia & Herzegovina|Bósnia e Herzegovina;BB|Barbade|Barbados|Barbados;BD|Bangladesh|Bangladesh|Bangladesh;" +
            "BE|Belgique|Belgium|Bélgica;BF|Burkina Faso|Burkina Faso|Burquina Faso;BG|Bulgarie|Bulgaria|Bulgária;BH|Bahreïn|Bahrain|Barein;" +
            "BI|Burundi|Burundi|Burundi;BJ|Bénin|Benin|Benin;BL|Saint-Barthélemy|St. Barthélemy|São Bartolomeu;BM|Bermudes|Bermuda|Bermudas;" +
            "BN|Brunei|Brunei|Brunei;BO|Bolivie|Bolivia|Bolívia;BQ|Pays-Bas caribéens|Caribbean Netherlands|Países Baixos Caribenhos;" +
            "BR|Brésil|Brazil|Brasil;BS|Bahamas|Bahamas|Bahamas;BT|Bhoutan|Bhutan|Butão;BV|Île Bouvet|Bouvet Island|Ilha Bouvet;" +
            "BW|Botswana|Botswana|Botsuana;BY|Biélorussie|Belarus|Bielorrússia;BZ|Belize|Belize|Belize;CA|Canada|Canada|Canadá;" +
            "CC|Îles Cocos|Cocos Islands|Ilhas Cocos;CD|Congo-Kinshasa|DR Congo|República Democrática do Congo;" +
            "CF|République centrafricaine|Central African Republic|República Centro-Africana;CG|Congo-Brazzaville|Congo|República do Congo;" +
            "CH|Suisse|Switzerland|Suíça;CI|Côte d’Ivoire|Côte d’Ivoire|Costa do Marfim;CK|Îles Cook|Cook Islands|Ilhas Cook;CL|Chili|Chile|Chile;" +
            "CM|Cameroun|Cameroon|Camarões;CN|Chine|China|China;CO|Colombie|Colombia|Colômbia;CR|Costa Rica|Costa Rica|Costa Rica;" +
            "CU|Cuba|Cuba|Cuba;CV|Cap-Vert|Cape Verde|Cabo Verde;CW|Curaçao|Curaçao|Curaçao;CX|Île Christmas|Christmas Island|Ilha Christmas;" +
            "CY|Chypre|Cyprus|Chipre;CZ|Tchéquie|Czechia|Tchéquia;DE|Allemagne|Germany|Alemanha;DJ|Djibouti|Djibouti|Djibuti;" +
            "DK|Danemark|Denmark|Dinamarca;DM|Dominique|Dominica|Dominica;DO|République dominicaine|Dominican Republic|República Dominicana;" +
            "DZ|Algérie|Algeria|Argélia;EC|Équateur|Ecuador|Equador;EE|Estonie|Estonia|Estônia;EG|Égypte|Egypt|Egito;" +
            "EH|Sahara occidental|Western Sahara|Saara Ocidental;ER|Érythrée|Eritrea|Eritreia;ES|Espagne|Spain|Espanha;" +
            "ET|Éthiopie|Ethiopia|Etiópia;FI|Finlande|Finland|Finlândia;FJ|Fidji|Fiji|Fiji;FK|Îles Malouines|Falkland Islands|Ilhas Malvinas;" +
            "FM|Micronésie|Micronesia|Micronésia;FO|Îles Féroé|Faroe Islands|Ilhas Faroé;FR|France|France|França;GA|Gabon|Gabon|Gabão;" +
            "GB|Royaume-Uni|United Kingdom|Reino Unido;GD|Grenade|Grenada|Granada;GE|Géorgie|Georgia|Geórgia;" +
            "GF|Guyane française|French Guiana|Guiana Francesa;GG|Guernesey|Guernsey|Guernsey;GH|Ghana|Ghana|Gana;" +
            "GI|Gibraltar|Gibraltar|Gibraltar;GL|Groenland|Greenland|Groenlândia;GM|Gambie|Gambia|Gâmbia;GN|Guinée|Guinea|Guiné;" +
            "GP|Guadeloupe|Guadeloupe|Guadalupe;GQ|Guinée équatoriale|Equatorial Guinea|Guiné Equatorial;GR|Grèce|Greece|Grécia;" +
            "GS|Géorgie du Sud|South Georgia|Geórgia do Sul;GT|Guatemala|Guatemala|Guatemala;GU|Guam|Guam|Guam;" +
            "GW|Guinée-Bissau|Guinea-Bissau|Guiné-Bissau;GY|Guyana|Guyana|Guiana;HK|Hong Kong|Hong Kong|Hong Kong;" +
            "HM|Îles Heard-et-MacDonald|Heard & McDonald Islands|Ilhas Heard e McDonald;HN|Honduras|Honduras|Honduras;HR|Croatie|Croatia|Croácia;" +
            "HT|Haïti|Haiti|Haiti;HU|Hongrie|Hungary|Hungria;ID|Indonésie|Indonesia|Indonésia;IE|Irlande|Ireland|Irlanda;IL|Israël|Israel|Israel;" +
            "IM|Île de Man|Isle of Man|Ilha de Man;IN|Inde|India|Índia;IO|Océan Indien britannique|British Indian Ocean|Oceano Índico Britânico;" +
            "IQ|Irak|Iraq|Iraque;IR|Iran|Iran|Irã;IS|Islande|Iceland|Islândia;IT|Italie|Italy|Itália;JE|Jersey|Jersey|Jersey;" +
            "JM|Jamaïque|Jamaica|Jamaica;JO|Jordanie|Jordan|Jordânia;JP|Japon|Japan|Japão;KE|Kenya|Kenya|Quênia;" +
            "KG|Kirghizstan|Kyrgyzstan|Quirguistão;KH|Cambodge|Cambodia|Camboja;KI|Kiribati|Kiribati|Quiribati;KM|Comores|Comoros|Comores;" +
            "KN|Saint-Christophe-et-Niévès|St. Kitts & Nevis|São Cristóvão e Névis;KP|Corée du Nord|North Korea|Coreia do Norte;" +
            "KR|Corée du Sud|South Korea|Coreia do Sul;KW|Koweït|Kuwait|Kuwait;KY|Îles Caïmans|Cayman Islands|Ilhas Cayman;" +
            "KZ|Kazakhstan|Kazakhstan|Cazaquistão;LA|Laos|Laos|Laos;LB|Liban|Lebanon|Líbano;LC|Sainte-Lucie|St. Lucia|Santa Lúcia;" +
            "LI|Liechtenstein|Liechtenstein|Liechtenstein;LK|Sri Lanka|Sri Lanka|Sri Lanka;LR|Liberia|Liberia|Libéria;LS|Lesotho|Lesotho|Lesoto;" +
            "LT|Lituanie|Lithuania|Lituânia;LU|Luxembourg|Luxembourg|Luxemburgo;LV|Lettonie|Latvia|Letônia;LY|Libye|Libya|Líbia;" +
            "MA|Maroc|Morocco|Marrocos;MC|Monaco|Monaco|Mônaco;MD|Moldavie|Moldova|Moldávia;ME|Monténégro|Montenegro|Montenegro;" +
            "MF|Saint-Martin|St. Martin|São Martinho;MG|Madagascar|Madagascar|Madagascar;MH|Îles Marshall|Marshall Islands|Ilhas Marshall;" +
            "MK|Macédoine du Nord|North Macedonia|Macedônia do Norte;ML|Mali|Mali|Mali;MM|Birmanie|Myanmar|Mianmar;MN|Mongolie|Mongolia|Mongólia;" +
            "MO|Macao|Macao|Macau;MP|Îles Mariannes du Nord|Northern Mariana Islands|Ilhas Marianas do Norte;MQ|Martinique|Martinique|Martinica;" +
            "MR|Mauritanie|Mauritania|Mauritânia;MS|Montserrat|Montserrat|Montserrat;MT|Malte|Malta|Malta;MU|Maurice|Mauritius|Maurício;" +
            "MV|Maldives|Maldives|Maldivas;MW|Malawi|Malawi|Malaui;MX|Mexique|Mexico|México;MY|Malaisie|Malaysia|Malásia;" +
            "MZ|Mozambique|Mozambique|Moçambique;NA|Namibie|Namibia|Namíbia;NC|Nouvelle-Calédonie|New Caledonia|Nova Caledônia;" +
            "NE|Niger|Niger|Níger;NF|Île Norfolk|Norfolk Island|Ilha Norfolk;NG|Nigeria|Nigeria|Nigéria;NI|Nicaragua|Nicaragua|Nicarágua;" +
            "NL|Pays-Bas|Netherlands|Países Baixos;NO|Norvège|Norway|Noruega;NP|Népal|Nepal|Nepal;NR|Nauru|Nauru|Nauru;NU|Niue|Niue|Niue;" +
            "NZ|Nouvelle-Zélande|New Zealand|Nova Zelândia;OM|Oman|Oman|Omã;PA|Panama|Panama|Panamá;PE|Pérou|Peru|Peru;" +
            "PF|Polynésie française|French Polynesia|Polinésia Francesa;PG|Papouasie-Nouvelle-Guinée|Papua New Guinea|Papua-Nova Guiné;" +
            "PH|Philippines|Philippines|Filipinas;PK|Pakistan|Pakistan|Paquistão;PL|Pologne|Poland|Polônia;" +
            "PM|Saint-Pierre-et-Miquelon|St. Pierre & Miquelon|São Pedro e Miquelão;PN|Îles Pitcairn|Pitcairn Islands|Ilhas Pitcairn;" +
            "PR|Porto Rico|Puerto Rico|Porto Rico;PS|Territoires palestiniens|Palestinian Territories|Territórios Palestinos;" +
            "PT|Portugal|Portugal|Portugal;PW|Palaos|Palau|Palau;PY|Paraguay|Paraguay|Paraguai;QA|Qatar|Qatar|Catar;RE|La Réunion|Réunion|Reunião;" +
            "RO|Roumanie|Romania|Romênia;RS|Serbie|Serbia|Sérvia;RU|Russie|Russia|Rússia;RW|Rwanda|Rwanda|Ruanda;" +
            "SA|Arabie saoudite|Saudi Arabia|Arábia Saudita;SB|Îles Salomon|Solomon Islands|Ilhas Salomão;SC|Seychelles|Seychelles|Seicheles;" +
            "SD|Soudan|Sudan|Sudão;SE|Suède|Sweden|Suécia;SG|Singapour|Singapore|Singapura;SH|Sainte-Hélène|St. Helena|Santa Helena;" +
            "SI|Slovénie|Slovenia|Eslovênia;SJ|Svalbard et Jan Mayen|Svalbard & Jan Mayen|Svalbard e Jan Mayen;SK|Slovaquie|Slovakia|Eslováquia;" +
            "SL|Sierra Leone|Sierra Leone|Serra Leoa;SM|Saint-Marin|San Marino|San Marino;SN|Sénégal|Senegal|Senegal;SO|Somalie|Somalia|Somália;" +
            "SR|Suriname|Suriname|Suriname;SS|Soudan du Sud|South Sudan|Sudão do Sul;" +
            "ST|Sao Tomé-et-Principe|São Tomé & Príncipe|São Tomé e Príncipe;SV|Salvador|El Salvador|El Salvador;" +
            "SX|Sint Maarten|Sint Maarten|Sint Maarten;SY|Syrie|Syria|Síria;SZ|Eswatini|Eswatini|Essuatíni;" +
            "TC|Îles Turques-et-Caïques|Turks & Caicos Islands|Ilhas Turcas e Caicos;TD|Tchad|Chad|Chade;" +
            "TF|Terres australes françaises|French Southern Territories|Territórios Franceses do Sul;TG|Togo|Togo|Togo;" +
            "TH|Thaïlande|Thailand|Tailândia;TJ|Tadjikistan|Tajikistan|Tadjiquistão;TK|Tokelau|Tokelau|Tokelau;" +
            "TL|Timor oriental|Timor-Leste|Timor-Leste;TM|Turkménistan|Turkmenistan|Turcomenistão;TN|Tunisie|Tunisia|Tunísia;TO|Tonga|Tonga|Tonga;" +
            "TR|Turquie|Türkiye|Turquia;TT|Trinité-et-Tobago|Trinidad & Tobago|Trinidad e Tobago;TV|Tuvalu|Tuvalu|Tuvalu;TW|Taïwan|Taiwan|Taiwan;" +
            "TZ|Tanzanie|Tanzania|Tanzânia;UA|Ukraine|Ukraine|Ucrânia;UG|Ouganda|Uganda|Uganda;" +
            "UM|Îles mineures des États-Unis|U.S. Outlying Islands|Ilhas menores dos EUA;US|États-Unis|United States|Estados Unidos;" +
            "UY|Uruguay|Uruguay|Uruguai;UZ|Ouzbékistan|Uzbekistan|Uzbequistão;VA|Vatican|Vatican City|Vaticano;" +
            "VC|Saint-Vincent-et-les Grenadines|St. Vincent & Grenadines|São Vicente e Granadinas;VE|Venezuela|Venezuela|Venezuela;" +
            "VG|Îles Vierges britanniques|British Virgin Islands|Ilhas Virgens Britânicas;" +
            "VI|Îles Vierges des États-Unis|U.S. Virgin Islands|Ilhas Virgens Americanas;VN|Viêt Nam|Vietnam|Vietnã;VU|Vanuatu|Vanuatu|Vanuatu;" +
            "WF|Wallis-et-Futuna|Wallis & Futuna|Wallis e Futuna;WS|Samoa|Samoa|Samoa;YE|Yémen|Yemen|Iêmen;YT|Mayotte|Mayotte|Mayotte;" +
            "ZA|Afrique du Sud|South Africa|África do Sul;ZM|Zambie|Zambia|Zâmbia;ZW|Zimbabwe|Zimbabwe|Zimbábue";
    }
}
