using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Plugin.Builtin {
    /// <summary>
    /// Phonemizer PT-BR to JP feito do zero para o OpenUtau.
    /// Converte letras em Português Brasileiro (PT-BR) para fonemas japoneses,
    /// com suporte automático a voicebanks VCV e CV (Hiragana e Romaji).
    /// </summary>
    [Phonemizer("Portuguese (BR) to Japanese", "PT-BR to JP", "Community", language: "PT")]
    public class PtBrToJpPhonemizer : Phonemizer {
        private USinger? singer;

        private static readonly HashSet<char> Vowels = new HashSet<char> { 'a', 'e', 'i', 'o', 'u' };

        // Tabela de conversão Romaji -> Hiragana padrão UTAU
        private static readonly Dictionary<string, string> RomajiToHiragana = new Dictionary<string, string> {
            { "a", "あ" }, { "i", "い" }, { "u", "う" }, { "e", "え" }, { "o", "お" },
            { "ka", "か" }, { "ki", "き" }, { "ku", "く" }, { "ke", "け" }, { "ko", "こ" },
            { "kya", "きゃ" }, { "kyu", "きゅ" }, { "kyo", "きょ" },
            { "sa", "さ" }, { "shi", "し" }, { "si", "し" }, { "su", "す" }, { "se", "せ" }, { "so", "そ" },
            { "sha", "しゃ" }, { "shu", "しゅ" }, { "she", "しぇ" }, { "sho", "しょ" },
            { "ta", "た" }, { "chi", "ち" }, { "ti", "ち" }, { "tsu", "つ" }, { "tu", "つ" }, { "te", "て" }, { "to", "と" },
            { "cha", "ちゃ" }, { "chu", "ちゅ" }, { "che", "ちぇ" }, { "cho", "ちょ" },
            { "na", "な" }, { "ni", "に" }, { "nu", "ぬ" }, { "ne", "ね" }, { "no", "の" },
            { "nya", "にゃ" }, { "nyu", "にゅ" }, { "nye", "にぇ" }, { "nyo", "にょ" },
            { "ha", "は" }, { "hi", "ひ" }, { "fu", "ふ" }, { "hu", "ふ" }, { "he", "へ" }, { "ho", "ほ" },
            { "hya", "ひゃ" }, { "hyu", "ひゅ" }, { "hyo", "ひょ" },
            { "fa", "ふぁ" }, { "fi", "ふぃ" }, { "fe", "ふぇ" }, { "fo", "ふぉ" },
            { "ma", "ま" }, { "mi", "み" }, { "mu", "む" }, { "me", "め" }, { "mo", "も" },
            { "mya", "みゃ" }, { "myu", "みゅ" }, { "myo", "みょ" },
            { "ya", "や" }, { "yu", "ゆ" }, { "ye", "いぇ" }, { "yo", "よ" },
            { "ra", "ら" }, { "ri", "り" }, { "ru", "る" }, { "re", "れ" }, { "ro", "ろ" },
            { "rya", "りゃ" }, { "ryu", "りゅ" }, { "rye", "りぇ" }, { "ryo", "りょ" },
            { "wa", "わ" }, { "wi", "うぃ" }, { "we", "うぇ" }, { "wo", "を" },
            { "n", "ん" }, { "nn", "ん" },
            { "ga", "が" }, { "gi", "ぎ" }, { "gu", "ぐ" }, { "ge", "げ" }, { "go", "ご" },
            { "gya", "ぎゃ" }, { "gyu", "ぎゅ" }, { "gyo", "ぎょ" },
            { "za", "ざ" }, { "ji", "じ" }, { "zi", "じ" }, { "zu", "ず" }, { "ze", "ぜ" }, { "zo", "ぞ" },
            { "ja", "じゃ" }, { "ju", "じゅ" }, { "je", "じぇ" }, { "jo", "じょ" },
            { "da", "だ" }, { "di", "でぃ" }, { "du", "どぅ" }, { "de", "で" }, { "do", "ど" },
            { "ba", "ば" }, { "bi", "び" }, { "bu", "ぶ" }, { "be", "べ" }, { "bo", "ぼ" },
            { "bya", "びゃ" }, { "byu", "びゅ" }, { "byo", "びょ" },
            { "pa", "ぱ" }, { "pi", "ぴ" }, { "pu", "ぷ" }, { "pe", "ぺ" }, { "po", "ぽ" },
            { "pya", "ぴゃ" }, { "pyu", "ぴゅ" }, { "pyo", "ぴょ" },
            { "va", "ヴぁ" }, { "vi", "ヴぃ" }, { "vu", "ヴ" }, { "ve", "ヴぇ" }, { "vo", "ヴぉ" },
            { "kwa", "くぁ" }, { "kwo", "くぉ" }, { "gwa", "ぐぁ" }, { "gwo", "ぐぉ" },
        };

        public override void SetSinger(USinger singer) => this.singer = singer;

        public override Result Process(
            Note[] notes,
            Note? prev,
            Note? next,
            Note? prevNeighbour,
            Note? nextNeighbour,
            Note[] prevs) {

            var note = notes[0];
            string rawLyric = (note.lyric ?? string.Empty).Trim();

            // Notas de extensão ("+", "+~", "+*") ou pausas ("R", "-")
            if (string.IsNullOrEmpty(rawLyric) || rawLyric == "-" || rawLyric.Equals("R", StringComparison.OrdinalIgnoreCase)) {
                return MakeSimpleResult(rawLyric);
            }

            if (rawLyric.StartsWith("+")) {
                return new Result { phonemes = Array.Empty<Phoneme>() };
            }

            var attr0 = note.phonemeAttributes?.FirstOrDefault(a => a.index == 0) ?? default;
            string color = attr0.voiceColor ?? GetParentVoiceColor();
            int tone = note.tone + (attr0.toneShift ?? GetParentToneShift());
            int? alt = attr0.alternate ?? GetParentAlternate();

            // 1. Extrai dica fonética opcional entre colchetes: ex. "casa[ka za]" ou "[にゃ]"
            List<string> jpUnits = ExtractPhoneticHint(rawLyric);
            if (jpUnits.Count == 0) {
                jpUnits = ConvertPtBrToJapaneseUnits(rawLyric);
            }

            if (jpUnits.Count == 0) {
                return MakeSimpleResult(rawLyric);
            }

            // Descobre a vogal anterior para conexões VCV
            string prevVowel = GetTrailingVowel(prevNeighbour);
            int totalDuration = notes.Sum(n => n.duration);
            var resultPhonemes = new List<Phoneme>();

            // Distribui múltiplos fonemas dentro da duração da nota
            // (ex.: sílabas com encontro consonantal "pra" -> ["pu", "ra"] ou ditongo nasal "ão" -> ["a", "u", "n"])
            int count = jpUnits.Count;
            int prefixStep = count > 1 ? Math.Max(15, Math.Min(60, totalDuration / (count + 1))) : 0;

            for (int i = 0; i < count; i++) {
                string unit = jpUnits[i];
                int pos = (i == 0) ? 0 : i * prefixStep;
                if (i == count - 1 && count > 1) {
                    pos = Math.Min(pos, Math.Max(0, totalDuration - 30));
                }

                string leadingVowel = (i == 0) ? prevVowel : GetVowelOfUnit(jpUnits[i - 1]);
                string resolvedAlias = ResolveJapaneseAlias(unit, leadingVowel, tone, color, alt);

                resultPhonemes.Add(new Phoneme {
                    phoneme = resolvedAlias,
                    position = pos,
                });
            }

            return new Result {
                phonemes = resultPhonemes.ToArray()
            };
        }

        /// <summary>
        /// Extrai fonemas explícitos se o usuário escrever algo como palavra[ka za] ou [にゃ].
        /// </summary>
        private static List<string> ExtractPhoneticHint(string lyric) {
            var match = Regex.Match(lyric, @"\[([^\]]+)\]");
            if (!match.Success) {
                return new List<string>();
            }
            return match.Groups[1].Value
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .ToList();
        }

        /// <summary>
        /// Converte uma sílaba ou palavra em PT-BR para uma sequência de unidades japonesas (Romaji).
        /// </summary>
        private static List<string> ConvertPtBrToJapaneseUnits(string ptBrText) {
            string text = NormalizePtBr(ptBrText);
            var units = new List<string>();
            int i = 0;

            while (i < text.Length) {
                char c = text[i];

                // Vogais nasais marcadas por '~' (ex: a~, o~) geradas na normalização
                if (c == '~') {
                    i++;
                    continue;
                }

                // 1. Vogais isoladas ou início de sílaba vocálica
                if (Vowels.Contains(c)) {
                    units.Add(c.ToString());
                    if (i + 1 < text.Length && text[i + 1] == '~') {
                        units.Add("n");
                        i += 2;
                        continue;
                    }
                    i++;
                    continue;
                }

                // 2. H muda no início
                if (c == 'h') {
                    i++;
                    continue;
                }

                // 3. Consoantes + possíveis dígrafos
                string onset = ParseOnset(text, ref i);

                // Se há vogal após o onset
                if (i < text.Length && Vowels.Contains(text[i])) {
                    char v = text[i];
                    bool isNasal = (i + 1 < text.Length && text[i + 1] == '~');
                    i += isNasal ? 2 : 1;

                    // Ajustes fonéticos PT-BR -> JP
                    string syllable = MapOnsetVowelToJapanese(onset, v);
                    units.Add(syllable);

                    if (isNasal) {
                        units.Add("n");
                    }
                } else {
                    // Consoante em coda (fim de sílaba/palavra)
                    units.AddRange(MapCodaConsonantToJapanese(onset));
                }
            }

            return units;
        }

        /// <summary>
        /// Normaliza acentos PT-BR e marca vogais nasais (ã, õ, V+m/n antes de consoante ou fim).
        /// </summary>
        private static string NormalizePtBr(string input) {
            string lower = input.ToLowerInvariant().Trim();
            var sb = new StringBuilder();

            foreach (char ch in lower) {
                switch (ch) {
                    case 'á': case 'à': case 'â': sb.Append('a'); break;
                    case 'é': case 'ê': sb.Append('e'); break;
                    case 'í': sb.Append('i'); break;
                    case 'ó': case 'ô': sb.Append('o'); break;
                    case 'ú': case 'ü': sb.Append('u'); break;
                    case 'ã': sb.Append("a~"); break;
                    case 'õ': sb.Append("o~"); break;
                    case 'ç': sb.Append('s'); break;
                    default:
                        if (char.IsLetter(ch)) {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            string cleaned = sb.ToString();
            // Transforma V + (m|n) em coda em V~ (ex: "cam-po" -> "ca~po", "sim" -> "si~")
            cleaned = Regex.Replace(cleaned, @"([aeiou])([mn])(?![aeiouh~])", "$1~");
            return cleaned;
        }

        private static string ParseOnset(string text, ref int i) {
            // Dígrafos de 2 letras
            if (i + 1 < text.Length) {
                string two = text.Substring(i, 2);
                if (two == "ch" || two == "nh" || two == "lh" || two == "rr" || two == "ss" || two == "sc" || two == "qu" || two == "gu") {
                    i += 2;
                    return two;
                }
            }

            char c = text[i++];
            return c.ToString();
        }

        private static string MapOnsetVowelToJapanese(string onset, char vowel) {
            string v = vowel.ToString();

            switch (onset) {
                case "ch":
                case "x":
                    return vowel switch {
                        'a' => "sha",
                        'e' => "she",
                        'i' => "shi",
                        'o' => "sho",
                        'u' => "shu",
                        _ => "sha"
                    };

                case "nh":
                    return vowel switch {
                        'a' => "nya",
                        'e' => "nye",
                        'i' => "ni",
                        'o' => "nyo",
                        'u' => "nyu",
                        _ => "nya"
                    };

                case "lh":
                    return vowel switch {
                        'a' => "rya",
                        'e' => "rye",
                        'i' => "ri",
                        'o' => "ryo",
                        'u' => "ryu",
                        _ => "rya"
                    };

                case "rr":
                    return vowel == 'u' ? "fu" : "h" + v;

                case "r":
                    return "r" + v;

                case "qu":
                    if (vowel == 'e' || vowel == 'i') return "k" + v;
                    if (vowel == 'a') return "kwa";
                    return "ko";

                case "gu":
                    if (vowel == 'e' || vowel == 'i') return "g" + v;
                    if (vowel == 'a') return "gwa";
                    return "go";

                case "c":
                    if (vowel == 'e' || vowel == 'i') return vowel == 'i' ? "shi" : "se";
                    return "k" + v;

                case "g":
                    if (vowel == 'e' || vowel == 'i') return vowel == 'i' ? "ji" : "je";
                    return "g" + v;

                case "j":
                    return vowel == 'i' ? "ji" : "j" + v;

                case "s":
                case "ss":
                case "sc":
                    return vowel == 'i' ? "shi" : "s" + v;

                case "z":
                    return vowel == 'i' ? "ji" : "z" + v;

                case "t":
                    // Palatalização típica do PT-BR: "ti" -> "chi"
                    if (vowel == 'i') return "chi";
                    if (vowel == 'u') return "tsu";
                    return "t" + v;

                case "d":
                    // Palatalização típica do PT-BR: "di" -> "ji"
                    if (vowel == 'i') return "ji";
                    return "d" + v;

                case "f":
                    return vowel == 'u' ? "fu" : "f" + v;

                case "l":
                    // Japonês não possui /l/, mapeado para 'r'
                    return "r" + v;

                case "v":
                    return vowel == 'u' ? "vu" : "v" + v;

                default:
                    return onset + v;
            }
        }

        private static IEnumerable<string> MapCodaConsonantToJapanese(string coda) {
            switch (coda) {
                case "l":
                    // L em coda no PT-BR vocaliza para "u" (ex: "sol" -> "so u", "brasil" -> "bra zi u")
                    yield return "u";
                    break;
                case "m":
                case "n":
                    yield return "n";
                    break;
                case "r":
                    yield return "ru";
                    break;
                case "s":
                case "ss":
                case "z":
                    yield return "su";
                    break;
                case "x":
                    yield return "kusu";
                    break;
                case "ch":
                    yield return "chi";
                    break;
                case "t":
                case "d":
                    yield return coda == "t" ? "to" : "do";
                    break;
                case "p":
                case "b":
                case "k":
                case "c":
                case "g":
                case "f":
                case "v":
                    yield return coda + "u";
                    break;
                default:
                    yield return coda;
                    break;
            }
        }

        /// <summary>
        /// Resolve o alias final na tabela oto.ini do voicebank:
        /// Tenta VCV (Hiragana e Romaji) -> CV (Hiragana e Romaji) -> fallback seguro.
        /// </summary>
        private string ResolveJapaneseAlias(string romajiUnit, string prevVowel, int tone, string color, int? alt) {
            if (singer == null) {
                return RomajiToHiragana.TryGetValue(romajiUnit, out var hiraDefault) ? hiraDefault : romajiUnit;
            }

            string hiragana = RomajiToHiragana.TryGetValue(romajiUnit, out var hira) ? hira : romajiUnit;
            string altSuffix = alt?.ToString() ?? string.Empty;

            var candidates = new List<string>();

            // 1. Prioridade VCV (ex: "a か", "- か", "a ka", "- ka")
            if (!string.IsNullOrEmpty(prevVowel)) {
                candidates.Add($"{prevVowel} {hiragana}");
                candidates.Add($"{prevVowel} {romajiUnit}");
            }

            // 2. Prioridade CV (ex: "か", "ka")
            candidates.Add(hiragana);
            candidates.Add(romajiUnit);

            // 3. Fallback para 'v' -> 'b' em bancos japoneses que não têm ヴ
            if (romajiUnit.StartsWith("v")) {
                string bVariant = "b" + romajiUnit.Substring(1);
                if (RomajiToHiragana.TryGetValue(bVariant, out var bHira)) {
                    if (!string.IsNullOrEmpty(prevVowel)) candidates.Add($"{prevVowel} {bHira}");
                    candidates.Add(bHira);
                }
            }

            foreach (var cand in candidates) {
                if (!string.IsNullOrEmpty(altSuffix) && singer.TryGetMappedOto(cand + altSuffix, tone, color, out var otoAlt)) {
                    return otoAlt.Alias;
                }
                if (singer.TryGetMappedOto(cand, tone, color, out var oto)) {
                    return oto.Alias;
                }
            }

            return hiragana;
        }

        private string GetTrailingVowel(Note? prevNeighbour) {
            if (prevNeighbour == null || string.IsNullOrWhiteSpace(prevNeighbour.Value.lyric)) {
                return "-";
            }

            string norm = NormalizePtBr(prevNeighbour.Value.lyric);
            if (norm.EndsWith("~")) {
                return "n";
            }

            for (int i = norm.Length - 1; i >= 0; i--) {
                if (Vowels.Contains(norm[i])) {
                    return norm[i].ToString();
                }
            }

            return "-";
        }

        private static string GetVowelOfUnit(string romajiUnit) {
            if (romajiUnit == "n" || romajiUnit == "nn") return "n";
            for (int i = romajiUnit.Length - 1; i >= 0; i--) {
                if (Vowels.Contains(romajiUnit[i])) {
                    return romajiUnit[i].ToString();
                }
            }
            return "-";
        }
    }
}
