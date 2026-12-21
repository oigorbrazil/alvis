const indicadores = [
  { nome: "selic", titulo: "Meta da Selic", antes: "", depois: "%", casas: 2 },
  { nome: "ipca", titulo: "Inflação em 12 meses", antes: "", depois: "%", casas: 2 },
  { nome: "dolar", titulo: "Dólar", antes: "R$ ", depois: "", casas: 2 },
  { nome: "desemprego", titulo: "Desemprego", antes: "", depois: "%", casas: 1 },
];
const quando = document.querySelector("#quando"), painel = document.querySelector("#painel"), botao = document.querySelector("#atualizar");

function cria(nome, texto) {
  const um = document.createElement(nome);
  um.textContent = texto;
  return um;
}

function linha(valores) {
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg"), traco = document.createElementNS("http://www.w3.org/2000/svg", "path");
  const menor = Math.min(...valores), altura = Math.max(...valores) - menor || 1;
  svg.setAttribute("viewBox", "0 0 100 60");
  svg.setAttribute("preserveAspectRatio", "none");
  svg.setAttribute("aria-hidden", "true");
  traco.setAttribute("d", valores.map((v, i) => `${i ? "L" : "M"}${(i / Math.max(1, valores.length - 1)) * 100} ${56 - ((v - menor) / altura) * 52}`).join(""));
  svg.append(traco);
  return svg;
}

function mostrar({ atualizado, fontes }) {
  quando.textContent = atualizado
    ? "Atualizado em " + new Date(atualizado).toLocaleString("pt-BR", { day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" })
    : "Ainda sem dados";
  painel.replaceChildren(...indicadores.map(({ nome, titulo, antes, depois, casas }) => {
    const caixa = document.createElement("section"), dados = fontes[nome]?.dados;
    caixa.append(cria("h2", titulo));
    if (!Array.isArray(dados) || !dados.length) {
      caixa.append(cria("p", "Não foi possível buscar agora."));
      return caixa;
    }
    const valores = dados.map((um) => Number(um.valor)), ultimo = dados[dados.length - 1];
    const numero = valores[valores.length - 1].toLocaleString("pt-BR", { minimumFractionDigits: casas, maximumFractionDigits: casas });
    caixa.append(cria("strong", antes + numero + depois), cria("p", "Em " + ultimo.data), linha(valores));
    return caixa;
  }));
}

botao.onclick = async () => {
  botao.disabled = true;
  botao.textContent = "Atualizando";
  try { mostrar(await espaco.atualizar()); }
  catch (erro) { quando.textContent = erro.message; }
  botao.disabled = false;
  botao.textContent = "Atualizar dados";
};
espaco.internet().then(mostrar);
