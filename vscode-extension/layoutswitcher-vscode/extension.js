const net = require("net");
const vscode = require("vscode");

const PIPE_PATH = "\\\\.\\pipe\\LayoutSwitcher.VsCodeBridge";

// Та же таблица соответствий QWERTY/JCUKEN, что и в desktop core.
const keyPairs = [
  ["q", "Q", "й", "Й"], ["w", "W", "ц", "Ц"], ["e", "E", "у", "У"],
  ["r", "R", "к", "К"], ["t", "T", "е", "Е"], ["y", "Y", "н", "Н"],
  ["u", "U", "г", "Г"], ["i", "I", "ш", "Ш"], ["o", "O", "щ", "Щ"],
  ["p", "P", "з", "З"], ["[", "{", "х", "Х"], ["]", "}", "ъ", "Ъ"],
  ["a", "A", "ф", "Ф"], ["s", "S", "ы", "Ы"], ["d", "D", "в", "В"],
  ["f", "F", "а", "А"], ["g", "G", "п", "П"], ["h", "H", "р", "Р"],
  ["j", "J", "о", "О"], ["k", "K", "л", "Л"], ["l", "L", "д", "Д"],
  [";", ":", "ж", "Ж"], ["'", "\"", "э", "Э"], ["z", "Z", "я", "Я"],
  ["x", "X", "ч", "Ч"], ["c", "C", "с", "С"], ["v", "V", "м", "М"],
  ["b", "B", "и", "И"], ["n", "N", "т", "Т"], ["m", "M", "ь", "Ь"],
  [",", "<", "б", "Б"], [".", ">", "ю", "Ю"], ["/", "?", ".", ","],
  ["`", "~", "ё", "Ё"],
  ["1", "!", "1", "!"], ["2", "@", "2", "\""], ["3", "#", "3", "№"],
  ["4", "$", "4", ";"], ["5", "%", "5", "%"], ["6", "^", "6", ":"],
  ["7", "&", "7", "?"], ["8", "*", "8", "*"], ["9", "(", "9", "("],
  ["0", ")", "0", ")"], ["-", "_", "-", "_"], ["=", "+", "=", "+"],
  ["\\", "|", "\\", "/"]
];

const enToRu = new Map();
const ruToEn = new Map();
for (const [en, enShift, ru, ruShift] of keyPairs) {
  // Храним обе стороны и оба регистра, чтобы selected-text conversion совпадал с desktop converter.
  enToRu.set(en, ru);
  enToRu.set(enShift, ruShift);
  ruToEn.set(ru, en);
  ruToEn.set(ruShift, enShift);
}

let server;

function activate(context) {
  // Именованный канал принимает короткие JSON-команды от tray-приложения.
  server = net.createServer(socket => {
    let pending = "";
    socket.setEncoding("utf8");
    socket.on("data", chunk => {
      pending += chunk;
      let newline;
      while ((newline = pending.indexOf("\n")) >= 0) {
        // Один запрос занимает одну строку, поэтому частичные TCP/pipe chunks собираются в pending.
        const line = pending.slice(0, newline).trim();
        pending = pending.slice(newline + 1);
        if (line.length > 0) {
          void handleLine(line, socket);
        }
      }
    });
  });

  server.on("error", error => {
    console.error("LayoutSwitcher bridge error:", error);
  });

  server.listen(PIPE_PATH);
  context.subscriptions.push({ dispose: () => server?.close() });
}

function deactivate() {
  server?.close();
}

async function handleLine(line, socket) {
  try {
    // Ошибка одного запроса не должна останавливать pipe server.
    const request = JSON.parse(line);
    const action = request.action ?? request.Action;
    const result = await transformSelection(action);
    socket.write(JSON.stringify(result) + "\n");
  } catch (error) {
    socket.write(JSON.stringify({ success: false, error: String(error) }) + "\n");
  }
}

async function transformSelection(action) {
  const editor = vscode.window.activeTextEditor;
  if (!editor) {
    return { success: false };
  }

  const selections = editor.selections.filter(selection => !selection.isEmpty);
  if (selections.length === 0) {
    // Если выделения нет, настольное приложение сможет перейти к своему сценарию последнего слова.
    return { success: false };
  }

  let targetLayout = "Unknown";
  await editor.edit(editBuilder => {
    // VSCode сам корректно применяет edits к нескольким выделениям и сохраняет undo stack.
    for (const selection of selections) {
      const source = editor.document.getText(selection);
      const result = transformText(source, action);
      if (targetLayout === "Unknown" && result.targetLayout) {
        targetLayout = result.targetLayout;
      }

      editBuilder.replace(selection, result.text);
    }
  }, { undoStopBefore: true, undoStopAfter: true });

  return { success: true, targetLayout };
}

function transformText(text, action) {
  // Действия совпадают с HotkeyAction в настольном приложении, но передаются строкой через pipe.
  switch (action) {
    case "convertLayout":
      return convertLayout(text);
    case "upperCase":
      return { text: text.toLocaleUpperCase(), targetLayout: "Unknown" };
    case "lowerCase":
      return { text: text.toLocaleLowerCase(), targetLayout: "Unknown" };
    case "invertCase":
      return { text: invertCase(text), targetLayout: "Unknown" };
    default:
      return { text, targetLayout: "Unknown" };
  }
}

function convertLayout(text) {
  // Направление выбирается по преобладающему алфавиту, как в C# converter.
  const direction = detectDirection(text);
  const map = direction === "RussianToEnglish" ? ruToEn : enToRu;
  let converted = "";
  for (const ch of text) {
    converted += map.get(ch) ?? ch;
  }

  return {
    text: converted,
    targetLayout: direction === "RussianToEnglish" ? "English" : "Russian"
  };
}

function detectDirection(text) {
  // Нейтральные символы не влияют на выбор направления.
  let latin = 0;
  let cyrillic = 0;
  for (const ch of text) {
    if (/^[a-zA-Z]$/.test(ch)) {
      latin++;
    } else if (/^[а-яА-ЯёЁ]$/.test(ch)) {
      cyrillic++;
    }
  }

  return cyrillic > latin ? "RussianToEnglish" : "EnglishToRussian";
}

function invertCase(text) {
  // Локализованное преобразование покрывает и кириллицу, и латиницу.
  let result = "";
  for (const ch of text) {
    const upper = ch.toLocaleUpperCase();
    const lower = ch.toLocaleLowerCase();
    result += ch === upper && ch !== lower ? lower : upper;
  }

  return result;
}

module.exports = { activate, deactivate };
