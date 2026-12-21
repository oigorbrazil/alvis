const etapas = ["Novo", "Conversando", "Fechado"];
let dados = { clientes: [] };
const quadro = document.querySelector("#quadro");

function desenhar() {
  quadro.replaceChildren(...etapas.map((etapa) => {
    const coluna = document.createElement("section");
    const titulo = document.createElement("h2");
    titulo.textContent = etapa;
    coluna.append(titulo, ...dados.clientes.filter((c) => c.etapa === etapa).map((c) => {
      const cartao = document.createElement("button");
      cartao.textContent = c.nome;
      cartao.onclick = () => { c.etapa = etapas[(etapas.indexOf(etapa) + 1) % etapas.length]; guardar(); };
      return cartao;
    }));
    return coluna;
  }));
}

function guardar() { desenhar(); return espaco.salvar(dados); }

document.querySelector("#novo").onsubmit = (e) => {
  e.preventDefault();
  dados.clientes.push({ nome: e.target.nome.value.trim(), etapa: "Novo" });
  e.target.reset();
  guardar();
};
espaco.ler(dados).then((d) => { dados = d; desenhar(); });
