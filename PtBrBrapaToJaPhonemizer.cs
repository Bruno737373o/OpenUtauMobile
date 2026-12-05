using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Plugin.Builtin {
    /// <summary>
    /// Phonemizer PT-BR BRAPA to JA feito do zero para o OpenUtau.
    /// Converte notação fonética BRAPA (separada por espaços ou compacta, ex.: "p r a", "m in", "ch a w")
    /// para fonemas japoneses, com suporte automático a voicebanks VCV e CV (Hiragana e Romaji).
    /// </summary>
    [Phonemizer("Portuguese (BR) BRAPA to Japanese", "PT-BR BRAPA to JA", "Community", language: "PT")]
    public class PtBrBrapaToJaPhonemizer : Phonemizer {
        private USinger? singer;

        private static readonly HashSet<char> JpVowels = new HashSet<char> { 'a', 'e', 'i', 'o', 'u' };

        // Vogais BRAPA -> (vogal japonesa base, é nasal?)
        private static readonly Dictionary<string, (char vowel, bool nasal)> BrapaVowels = new Dictionary<string, (char, bool)> {
            { "a",   ('a', false) },
            { "ax",  ('a', false) },
            { "ah",  ('a', false) },
            { "oa",  ('a', false) },
            { "an",  ('a', true)  },
            { "ahn", ('a', true)  },
            { "e",   ('e', false) },
            { "eh",  ('e', false) },
            { "ae",  ('e', false) },
            { "en",  ('e', true)  },
            { "ehn", ('e', true)  },
            { "aen", ('e', true)  },
            { "i",   ('i', false) },
            { "i0",  ('i', false) },
            { "in",  ('i', true)  },
            { "o",   ('o', false) },
            { "oh",  ('o', false) },
            { "on",  ('o', true)  },
            { "ohn", ('o', true)  },
            { "u",   ('u', false) },
            { "u0",  ('u', false) },
            { "un",  ('u', true)  },
        };

        // Ordem decrescente de tamanho para tokenização automática caso o usuário escreva sem espaços (ex: "min")
        private static readonly string[] AllBrapaTokensByLength = new[] {
            "ahn", "ehn", "aen", "ohn",
            "oa", "ax", "ah", "an", "eh", "en", "ae", "i0", "in", "oh", "on", "u0", "un",
            "ch", "dj", "lh", "nh", "sh", "zh", "rr", "hr", "rh",
            "a", "e", "i", "o", "u", "y", "w",
            "b", "d", "f", "g", "h", "k", "l", "m", "n", "p", "r", "s", "t", "v", "z"
        };

        private readonly struct JpUnit {
            public string Romaji { get; }
            public bool IsShortPrefix { get; }
            public bool IsNasalTail { get; }

            public JpUnit(string romaji, bool isShortPrefix = false, bool isNasalTail = false) {
                Romaji = romaji;
                IsShortPrefix = isShortPrefix;
                IsNasalTail = isNasalTail;
            }
        }

        // Tabela Romaji -> Hiragana padrão UTAU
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

            // Aceita conteúdo entre colchetes se houver, ex: "palavra[k a z a]" -> "k a z a"
            string brapaInput = ExtractBracketContent(rawLyric) ?? rawLyric;
            List<string> brapaTokens = TokenizeBrapa(brapaInput);
            List<JpUnit> jpUnits = ConvertBrapaToJapaneseUnits(brapaTokens);

            if (jpUnits.Count == 0) {
                return MakeSimpleResult(rawLyric);
            }

            string prevVowel = GetTrailingVowelFromPrevNote(prevNeighbour);
            int totalDuration = Math.Max(60, notes.Sum(n => n.duration));
            int[] positions = CalculatePhonemePositions(jpUnits, totalDuration);

            var resultPhonemes = new List<Phoneme>(jpUnits.Count);

            for (int i = 0; i < jpUnits.Count; i++) {
                string unit = jpUnits[i].Romaji;
                string leadingVowel = (i == 0) ? prevVowel : GetVowelOfUnit(jpUnits[i - 1].Romaji);
                string resolvedAlias = ResolveJapaneseAlias(unit, leadingVowel, tone, color, alt);

                resultPhonemes.Add(new Phoneme {
                    phoneme = resolvedAlias,
                    position = positions[i],
                });
            }

            return new Result {
                phonemes = resultPhonemes.ToArray()
            };
        }

        private static string? ExtractBracketContent(string lyric) {
            var match = Regex.Match(lyric, @"\[([^\]]+)\]");
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }

        private static List<string> TokenizeBrapa(string input) {
            string lower = input.ToLowerInvariant().Trim();
            if (lower.Contains(' ') || lower.Contains(',')) {
                return lower
                    .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.Trim())
                    .ToList();
            }

            // Tokenização gulosa se o usuário digitar sem espaços (ex: "pra", "min", "chaw")
            var tokens = new List<string>();
            int i = 0;
            while (i < lower.Length) {
                string? matched = null;
                foreach (var candidate in AllBrapaTokensByLength) {
                    if (lower.AsSpan(i).StartsWith(candidate.AsSpan(), StringComparison.Ordinal)) {
                        matched = candidate;
                        break;
                    }
                }
                if (matched != null) {
                    tokens.Add(matched);
                    i += matched.Length;
                } else {
                    i++;
                }
            }
            return tokens;
        }

        private static List<JpUnit> ConvertBrapaToJapaneseUnits(List<string> tokens) {
            var units = new List<JpUnit>();
            int i = 0;

            while (i < tokens.Count) {
                string tok = tokens[i];

                // 1. Vogal BRAPA isolada
                if (BrapaVowels.TryGetValue(tok, out var vInfo)) {
                    units.Add(new JpUnit(vInfo.vowel.ToString()));
                    if (vInfo.nasal) {
                        units.Add(new JpUnit("n", isNasalTail: true));
                    }
                    i++;
                    continue;
                }

                // 2. Semivogais BRAPA (y, w)
                if (tok == "y" || tok == "w") {
                    if (i + 1 < tokens.Count && BrapaVowels.TryGetValue(tokens[i + 1], out var nextV)) {
                        string glide = MapSemivowelVowel(tok, nextV.vowel);
                        units.Add(new JpUnit(glide));
                        if (nextV.nasal) {
                            units.Add(new JpUnit("n", isNasalTail: true));
                        }
                        i += 2;
                    } else {
                        units.Add(new JpUnit(tok == "y" ? "i" : "u", isNasalTail: units.Count > 0 && units[units.Count - 1].IsNasalTail));
                        i++;
                    }
                    continue;
                }

                // 3. Consoante seguida de vogal BRAPA
                if (i + 1 < tokens.Count && BrapaVowels.TryGetValue(tokens[i + 1], out var cvInfo)) {
                    string syllable = MapBrapaConsonantVowel(tok, cvInfo.vowel);
                    units.Add(new JpUnit(syllable));
                    if (cvInfo.nasal) {
                        // Se logo depois vier semivogal (ex: "n an w"), a semivogal vem antes do "n"
                        if (i + 2 < tokens.Count && (tokens[i + 2] == "y" || tokens[i + 2] == "w")) {
                            units.Add(new JpUnit(tokens[i + 2] == "y" ? "i" : "u", isNasalTail: true));
                            units.Add(new JpUnit("n", isNasalTail: true));
                            i += 3;
                            continue;
                        }
                        units.Add(new JpUnit("n", isNasalTail: true));
                    }
                    i += 2;
                    continue;
                }

                // 4. Consoante antes de outra consoante (encontro consonantal, ex: "p r a") ou em coda final
                bool isClusterPrefix = (i + 1 < tokens.Count);
                units.Add(new JpUnit(MapBrapaCodaOrCluster(tok, isClusterPrefix), isShortPrefix: isClusterPrefix));
                i++;
            }

            return units;
        }

        private static string MapSemivowelVowel(string semi, char vowel) {
            if (semi == "y") {
                return vowel switch {
                    'a' => "ya",
                    'e' => "ye",
                    'i' => "i",
                    'o' => "yo",
                    'u' => "yu",
                    _ => "ya"
                };
            }
            return vowel switch {
                'a' => "wa",
                'e' => "we",
                'i' => "wi",
                'o' => "wo",
                'u' => "u",
                _ => "wa"
            };
        }

        private static string MapBrapaConsonantVowel(string consonant, char vowel) {
            string v = vowel.ToString();
            switch (consonant) {
                case "ch":
                    return "ch" + v;
                case "dj":
                case "zh":
                    return vowel == 'i' ? "ji" : "j" + v;
                case "sh":
                    return "sh" + v;
                case "nh":
                    return vowel == 'i' ? "ni" : "ny" + v;
                case "lh":
                    return vowel == 'i' ? "ri" : "ry" + v;
                case "l":
                case "r":
                case "rh":
                    return "r" + v;
                case "rr":
                case "hr":
                case "h":
                    return vowel == 'u' ? "fu" : "h" + v;
                case "t":
                    if (vowel == 'i') return "chi";
                    if (vowel == 'u') return "tsu";
                    return "t" + v;
                case "d":
                    if (vowel == 'i') return "di";
                    return "d" + v;
                case "s":
                    return vowel == 'i' ? "shi" : "s" + v;
                case "z":
                    return vowel == 'i' ? "ji" : "z" + v;
                case "f":
                    return vowel == 'u' ? "fu" : "f" + v;
                case "v":
                    return vowel == 'u' ? "vu" : "v" + v;
                default:
                    return consonant + v;
            }
        }

        private static string MapBrapaCodaOrCluster(string consonant, bool isClusterPrefix) {
            switch (consonant) {
                case "m":
                case "n":
                    return "n";
                case "l":
                    return isClusterPrefix ? "ru" : "u";
                case "r":
                case "rh":
                    return "ru";
                case "rr":
                case "hr":
                case "h":
                    return "fu";
                case "s":
                case "z":
                    return "su";
                case "sh":
                    return "shu";
                case "ch":
                    return "chi";
                case "dj":
                case "zh":
                    return "ji";
                case "t":
                    return "to";
                case "d":
                    return "do";
                case "f":
                    return "fu";
                default:
                    return consonant + "u";
            }
        }

        private static int[] CalculatePhonemePositions(List<JpUnit> units, int totalDuration) {
            int count = units.Count;
            int[] positions = new int[count];
            positions[0] = 0;

            if (count <= 1) {
                return positions;
            }

            int prefixCount = 0;
            while (prefixCount < count - 1 && units[prefixCount].IsShortPrefix) {
                prefixCount++;
            }

            int cursor = 0;
            if (prefixCount > 0) {
                int prefixStep = Math.Max(30, Math.Min(55, totalDuration / (count + 4)));
                for (int i = 1; i <= prefixCount; i++) {
                    cursor = i * prefixStep;
                    positions[i] = cursor;
                }
            }

            int remainingUnits = count - prefixCount;
            if (remainingUnits > 1) {
                int remainingDuration = Math.Max(40, totalDuration - cursor);
                bool endsWithNasal = units[count - 1].IsNasalTail;

                if (endsWithNasal) {
                    int tailSpan = Math.Min((int)(remainingDuration * 0.35), 220 * (remainingUnits - 1));
                    int tailStart = cursor + Math.Max(30, remainingDuration - tailSpan);
                    int tailCount = remainingUnits - 1;

                    for (int j = 1; j < remainingUnits; j++) {
                        int idx = prefixCount + j;
                        int pos = tailStart + (int)Math.Round((j - 1) * (double)tailSpan / tailCount);
                        positions[idx] = Math.Min(pos, Math.Max(positions[idx - 1] + 20, totalDuration - 30));
                    }
                } else {
                    for (int j = 1; j < remainingUnits; j++) {
                        int idx = prefixCount + j;
                        int offset = (int)Math.Round(j * (double)remainingDuration / remainingUnits);
                        int pos = cursor + offset;
                        positions[idx] = Math.Min(pos, Math.Max(positions[idx - 1] + 20, totalDuration - 30));
                    }
                }
            }

            return positions;
        }

        private string ResolveJapaneseAlias(string romajiUnit, string prevVowel, int tone, string color, int? alt) {
            if (singer == null) {
                return RomajiToHiragana.TryGetValue(romajiUnit, out var hiraDefault) ? hiraDefault : romajiUnit;
            }

            string hiragana = RomajiToHiragana.TryGetValue(romajiUnit, out var hira) ? hira : romajiUnit;
            string altSuffix = alt?.ToString() ?? string.Empty;

            var candidates = new List<string>();

            if (!string.IsNullOrEmpty(prevVowel)) {
                candidates.Add($"{prevVowel} {hiragana}");
                candidates.Add($"{prevVowel} {romajiUnit}");
            }

            candidates.Add(hiragana);
            candidates.Add(romajiUnit);

            if (romajiUnit == "di") {
                if (!string.IsNullOrEmpty(prevVowel)) candidates.Add($"{prevVowel} じ");
                candidates.Add("じ");
            } else if (romajiUnit.StartsWith("v")) {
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

        private string GetTrailingVowelFromPrevNote(Note? prevNeighbour) {
            if (prevNeighbour == null || string.IsNullOrWhiteSpace(prevNeighbour.Value.lyric)) {
                return "-";
            }

            string prevInput = ExtractBracketContent(prevNeighbour.Value.lyric) ?? prevNeighbour.Value.lyric;
            var tokens = TokenizeBrapa(prevInput);
            if (tokens.Count == 0) {
                return "-";
            }

            var units = ConvertBrapaToJapaneseUnits(tokens);
            if (units.Count == 0) {
                return "-";
            }

            return GetVowelOfUnit(units[units.Count - 1].Romaji);
        }

        private static string GetVowelOfUnit(string romajiUnit) {
            if (romajiUnit == "n" || romajiUnit == "nn") return "n";
            for (int i = romajiUnit.Length - 1; i >= 0; i--) {
                if (JpVowels.Contains(romajiUnit[i])) {
                    return romajiUnit[i].ToString();
                }
            }
            return "-";
        }
    }
}
