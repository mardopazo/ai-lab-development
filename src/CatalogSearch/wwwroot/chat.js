"use strict";

const messages = document.getElementById("messages");
const form = document.getElementById("form");
const input = document.getElementById("input");
const send = document.getElementById("send");
const newChat = document.getElementById("new-chat");
const results = document.getElementById("results");
const noResults = document.getElementById("no-results");

let conversationId = null;
let questionNumber = 0;

// Text always goes in through textContent, never as HTML: it comes from the user or from the model.
function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function addBubble(kind, text) {
  const bubble = element("div", `bubble ${kind}`, text);
  bubble.append(element("time", "", new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })));
  messages.append(bubble);
  messages.scrollTop = messages.scrollHeight;
  return bubble;
}

function greet() {
  addBubble("theirs", "Hi! Tell me what you are looking for, in English or Spanish. For example: waterproof jacket under 80 dollars in size M");
}

function stockCell(stock) {
  const cell = element("td", "stock");
  stock.forEach(({ size, quantity }, index) => {
    if (index > 0) cell.append(" · ");
    const item = element("span", quantity > 0 ? "" : "sold-out", `${size}: ${quantity}`);
    if (quantity === 0) item.title = "Sold out";
    cell.append(item);
  });
  return cell;
}

function addTable(number, question, reply) {
  const card = element("article", "result");
  card.id = `result-${number}`;

  const header = element("header");
  const count = reply.products.length;
  header.append(element("h3", "", `${number}. ${question} (${count} ${count === 1 ? "product" : "products"})`));
  for (const call of reply.toolCalls) {
    header.append(element("code", "", `${call.name} ${JSON.stringify(call.input)}`));
  }

  const table = element("table");
  const headRow = table.createTHead().insertRow();
  for (const [title, className] of [["ID"], ["Product"], ["Category"], ["Color"], ["Price", "number"], ["Waterproof"], ["Stock by size"]]) {
    const cell = element("th", className, title);
    cell.scope = "col";
    headRow.append(cell);
  }

  const body = table.createTBody();
  for (const product of reply.products) {
    const row = body.insertRow();
    row.append(
      element("td", "id", product.id),
      element("td", "", product.name),
      element("td", "", product.category),
      element("td", "", product.color),
      element("td", "number", `$${product.price.toFixed(2)}`),
      element("td", "", product.waterproof ? "Yes" : "No"),
      stockCell(product.stock));
  }

  const wrap = element("div", "table-wrap");
  wrap.append(table);
  card.append(header, wrap);
  results.prepend(card); // Newest first, next to the chat.
  noResults.hidden = true;
  return card.id;
}

async function ask(question) {
  const response = await fetch("/api/chat", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ message: question, conversationId }),
  });
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.detail ?? "Something went wrong. Try again.");
  return body;
}

function setBusy(busy) {
  send.disabled = busy;
  newChat.disabled = busy;
}

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  const question = input.value.trim();
  if (!question || send.disabled) return;

  input.value = "";
  addBubble("mine", question);
  const typing = addBubble("theirs", "Typing…");
  setBusy(true);
  try {
    const reply = await ask(question);
    conversationId = reply.conversationId;
    const bubble = addBubble("theirs", reply.answer);
    if (reply.products.length > 0) {
      const link = element("a", "", "See the table");
      link.href = `#${addTable(++questionNumber, question, reply)}`;
      bubble.append(link);
    }
  } catch (error) {
    // fetch throws a TypeError when the server cannot be reached.
    addBubble("theirs error", error instanceof TypeError ? "The server is not responding." : error.message);
  } finally {
    typing.remove();
    setBusy(false);
    messages.scrollTop = messages.scrollHeight;
    input.focus();
  }
});

newChat.addEventListener("click", () => {
  conversationId = null;
  questionNumber = 0;
  messages.replaceChildren();
  results.replaceChildren();
  noResults.hidden = false;
  greet();
  input.focus();
});

fetch("/api/chat/model")
  .then((response) => response.json())
  .then((model) => {
    document.getElementById("model").textContent = model.isSimulated ? "Simulated model, no AI" : model.name;
  })
  .catch(() => {
    document.getElementById("model").textContent = "Offline";
  });

greet();
