// SPDX-License-Identifier: GPL-3.0-only

using KM.Formats.SwSh;

namespace KM.SwSh.Weatherman;

internal static class SwShWeathermanMessages
{
    internal static void AddChanges(string language, WeatherFile table, WeatherFile data, List<WeatherChange> changes)
    {
        var original = SwShGameTextFile.Parse(data.Vanilla).Lines;
        var keys = SwShAhtbFile.Parse(table.Vanilla).Entries.ToList();
        if (original.Count != 70 || keys.Count != original.Count + 1
            || keys[0].Name != "sub_event_135_campking_01" || keys[^1].Name != "msg_sub_event_135_max")
            throw new InvalidDataException("Unsupported Camping King message bank.");
        var messages = Lines(language).Select(line => new SwShGameTextLine(line, 0)).ToArray();
        for (var i = 1; i <= messages.Length; i++)
        {
            var key = SwShWeathermanScript.Key(i);
            keys.Insert(keys.Count - 1, new(SwShGfPackFile.HashFnv1a64(key), key));
        }
        var expanded = new SwShAhtbFile(keys).Write();
        if (!SwShAhtbFile.Parse(expanded).Entries.SequenceEqual(keys))
            throw new InvalidDataException("The Weatherman message keys did not round trip.");
        changes.Add(new(table, table.Vanilla, expanded));

        // Preserve edits to every existing line. Never remove an unknown suffix.
        var current = SwShGameTextFile.Parse(data.Source);
        var lines = current.Lines.ToList();
        var installed = lines.Count == original.Count + messages.Length;
        if (installed && lines.Skip(original.Count).SequenceEqual(messages))
            lines.RemoveRange(original.Count, messages.Length);
        if (lines.Count != original.Count) throw new InvalidDataException("Incompatible Weatherman dialogue.");
        byte[] Encode()
        {
            var bytes = current.WriteStructural(lines, GameTextNullLineEncoding.PayloadCountTwo);
            if (!SwShGameTextFile.Parse(bytes).Lines.SequenceEqual(lines))
                throw new InvalidDataException("Weatherman dialogue did not round trip.");
            return bytes;
        }
        var off = !installed ? data.Source : lines.SequenceEqual(original) ? data.Vanilla : Encode();
        lines.AddRange(messages);
        changes.Add(new(data, off, installed ? data.Source : Encode()));
    }

    // Script IDs 1..9 are dialogue, 10..18 weather choices and 19..20 navigation.
    private static string[] Lines(string language) => language switch
    {
        "English" =>
        [
            "Hello there! I'm the Weatherman.\\nI can change the weather... for a fee.",
            "It will cost you \uE3005000.\\nWould you like to do that?",
            "Splendid! What would you like\\nthe weather to be?",
            "Are you sure?",
            "Close your eyes for a moment.",
            "Speak to me if you want to change\\nthe weather again.",
            "Come speak to me when you want\\nthe weather changed.",
            "You don't have enough money.",
            "The weather can't be changed right now.",
            "None", "Overcast", "Rain", "Thunderstorm", "Intense Sun",
            "Snow", "Snowstorm", "Sandstorm", "Heavy Fog",
            "▶ Next page", "◀ Previous page",
        ],
        "Spanish" =>
        [
            "¡Hola! Soy el hombre del tiempo.\\nPuedo cambiar el clima... por un precio.",
            "Te costará \uE3005000.\\n¿Quieres que lo haga?",
            "¡Estupendo!\\n¿Qué tiempo prefieres?",
            "¿Seguro?",
            "Cierra los ojos un momento.",
            "Habla conmigo si quieres\\nvolver a cambiar el tiempo.",
            "Vuelve cuando quieras\\ncambiar el tiempo.",
            "No tienes suficiente dinero.",
            "Ahora mismo no puedo\\ncambiar el tiempo.",
            "Despejado", "Nublado", "Lluvia", "Tormenta", "Sol intenso",
            "Nieve", "Ventisca", "Tormenta de arena", "Niebla espesa",
            "▶ Siguiente", "◀ Anterior",
        ],
        "French" =>
        [
            "Bonjour ! Je suis Monsieur Météo.\\nJe change le temps... contre paiement.",
            "Ça te coûtera 5000 \uE300.\\nÇa te dit ?",
            "Parfait ! Quel temps veux-tu ?",
            "Tu confirmes ?",
            "Ferme les yeux un instant.",
            "Reviens me voir si tu veux encore\\nchanger le temps.",
            "Viens me voir quand tu voudras\\nchanger le temps.",
            "Tu n’as pas assez d’argent.",
            "Je ne peux pas changer le temps\\npour le moment.",
            "Ciel dégagé", "Ciel couvert", "Pluie", "Orage", "Grand soleil",
            "Neige", "Blizzard", "Tempête de sable", "Brouillard épais",
            "▶ Suite", "◀ Retour",
        ],
        "German" =>
        [
            "Hallo! Ich bin der Wettermann.\\nIch ändere das Wetter gegen Gebühr.",
            "Das kostet dich 5000 \uE300.\\nMöchtest du das?",
            "Prima! Welches Wetter hättest du gern?",
            "Bist du sicher?",
            "Schließ kurz die Augen.",
            "Sprich mich an, wenn du das Wetter\\nerneut ändern möchtest.",
            "Komm zu mir, wenn du das Wetter\\nändern möchtest.",
            "Du hast nicht genug Geld.",
            "Im Moment kann ich das Wetter\\nnicht ändern.",
            "Klar", "Bewölkt", "Regen", "Gewitter", "Starke Sonne",
            "Schnee", "Schneesturm", "Sandsturm", "Dichter Nebel",
            "▶ Weiter", "◀ Zurück",
        ],
        "Italian" =>
        [
            "Ciao! Sono il signore del meteo.\\nCambio il tempo... a pagamento.",
            "Ti costerà 5000 \uE300.\\nVuoi farlo?",
            "Splendido! Che tempo vorresti?",
            "Confermi?",
            "Chiudi gli occhi per un momento.",
            "Parlami se vuoi cambiare\\ndi nuovo il tempo.",
            "Torna da me quando vorrai\\ncambiare il tempo.",
            "Non hai abbastanza soldi.",
            "Ora non posso cambiare il tempo.",
            "Sereno", "Nuvoloso", "Pioggia", "Temporale", "Sole intenso",
            "Neve", "Bufera di neve", "Tempesta di sabbia", "Nebbia fitta",
            "▶ Avanti", "◀ Indietro",
        ],
        "JPN" =>
        [
            "やあ！　わしは　おてんきおじさん。\\nおかねで　てんきを　かえるよ。",
            "５０００\uE300　かかるけど　いいかい？",
            "よし！　どんな　てんきが　いい？",
            "ほんとうに　いいかい？",
            "ちょっと　めを　とじてごらん。",
            "また　てんきを　かえたくなったら\\nはなしかけてね。",
            "てんきを　かえたくなったら\\nはなしかけてね。",
            "おかねが　たりないよ。",
            "いまは　てんきを　かえられないよ。",
            "はれ", "くもり", "あめ", "らいう", "ひでり",
            "ゆき", "ふぶき", "すなあらし", "こいきり",
            "▶ つぎへ", "◀ まえへ",
        ],
        "JPN_KANJI" =>
        [
            "やあ！　わしは　お天気おじさん。\\nお金で　天気を　変えるよ。",
            "５０００\uE300　かかるけど　いいかい？",
            "よし！　どんな　天気が　いい？",
            "本当に　いいかい？",
            "ちょっと　目を　閉じてごらん。",
            "また　天気を　変えたくなったら\\n話しかけてね。",
            "天気を　変えたくなったら\\n話しかけてね。",
            "お金が　足りないよ。",
            "今は　天気を　変えられないよ。",
            "晴れ", "曇り", "雨", "雷雨", "日照り",
            "雪", "吹雪", "砂嵐", "濃霧",
            "▶ 次へ", "◀ 前へ",
        ],
        "Korean" =>
        [
            "안녕! 나는 날씨 아저씨란다.\\n돈을 받고 날씨를 바꿔 주지.",
            "5000\uE300이 드는데 바꿀래?",
            "좋아! 어떤 날씨로 할까?",
            "정말로 바꿀까?",
            "잠깐 눈을 감아 보렴.",
            "다시 날씨를 바꾸고 싶으면\\n말을 걸어 주렴.",
            "날씨를 바꾸고 싶을 때\\n말을 걸어 주렴.",
            "돈이 부족하구나.",
            "지금은 날씨를 바꿀 수 없단다.",
            "맑음", "흐림", "비", "뇌우", "쾌청",
            "눈", "눈보라", "모래바람", "짙은 안개",
            "▶ 다음", "◀ 이전",
        ],
        "Simp_Chinese" =>
        [
            "你好！我是天气大叔。\\n我能改变天气……不过要收费哦。",
            "需要５０００\uE300。要改变天气吗？",
            "太好了！你想要什么天气？",
            "确定吗？",
            "请闭一会儿眼睛。",
            "还想改变天气的话，就再来找我吧。",
            "想改变天气的时候就来找我吧。",
            "你的钱不够哦。",
            "现在无法改变天气。",
            "晴天", "阴天", "雨天", "雷雨", "大晴天",
            "下雪", "暴风雪", "沙暴", "浓雾",
            "▶ 下一页", "◀ 上一页",
        ],
        "Trad_Chinese" =>
        [
            "你好！我是天氣大叔。\\n我能改變天氣……不過要收費喔。",
            "需要５０００\uE300。要改變天氣嗎？",
            "太好了！你想要什麼天氣？",
            "確定嗎？",
            "請閉一下眼睛。",
            "還想改變天氣的話，就再來找我吧。",
            "想改變天氣的時候就來找我吧。",
            "你的錢不夠喔。",
            "現在無法改變天氣。",
            "晴天", "陰天", "雨天", "雷雨", "大晴天",
            "下雪", "暴風雪", "沙暴", "濃霧",
            "▶ 下一頁", "◀ 上一頁",
        ],
        _ => throw new InvalidDataException("Unsupported Weatherman language.")
    };
}
