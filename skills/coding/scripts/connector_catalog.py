"""The services that can be connected, all with an MCP server of their own maker.

Each address was checked on 2026-12-14: it answers, and its sign-in accepts an app that introduces itself (dynamic client
registration). Google asks for a client made by the person, and GitHub for a key. A service may still refuse an app it has
not approved, which the page then says.
"""
GOOGLE = "https://www.googleapis.com/auth/"
GROUPS = ("Produtividade", "Criação", "Marketing e vendas", "Finanças", "Desenvolvimento")
FEATURED = ("notion", "canva", "meta-ads")

# id: (name, letters, colour, group, what it is for, address, two requests to start with)
SERVICES = {
    "notion": ("Notion", "N", "#3B3A37", 0, "Páginas, bancos de dados e anotações da sua equipe.", "https://mcp.notion.com/mcp",
               ("Procure no Notion o que temos sobre o projeto atual e resuma.", "Crie no Notion uma página com a pauta da próxima reunião.")),
    "gmail": ("Gmail", "G", "#C5372C", 0, "Leia e-mails e prepare rascunhos de resposta.", "https://gmailmcp.googleapis.com/mcp/v1",
              ("Resuma os e-mails não lidos de hoje no Gmail.", "Prepare no Gmail um rascunho de resposta para o último e-mail importante.")),
    "google-agenda": ("Google Agenda", "31", "#2E6BD6", 0, "Veja e organize os seus compromissos.", "https://calendarmcp.googleapis.com/mcp/v1",
                      ("O que tenho na agenda do Google esta semana?", "Encontre uma hora livre amanhã à tarde na agenda do Google.")),
    "google-drive": ("Google Drive", "D", "#1E8449", 0, "Encontre e leia documentos, planilhas e arquivos.", "https://drivemcp.googleapis.com/mcp/v1",
                     ("Procure no Google Drive o contrato mais recente e resuma.", "Liste os arquivos que mudaram esta semana no Google Drive.")),
    "todoist": ("Todoist", "T", "#C93A28", 0, "Listas de tarefas, prazos e projetos.", "https://ai.todoist.net/mcp",
                ("O que vence hoje no Todoist?", "Adicione ao Todoist: revisar a proposta na sexta.")),
    "ticktick": ("TickTick", "T", "#3F68D8", 0, "Tarefas, hábitos e lembretes.", "https://mcp.ticktick.com",
                 ("O que está atrasado no TickTick?", "Crie no TickTick uma lista com as tarefas da semana.")),
    "evernote": ("Evernote", "E", "#128A3A", 0, "Notas e cadernos.", "https://mcp.evernote.com/mcp",
                 ("Procure no Evernote as notas da última reunião.", "Crie no Evernote uma nota com as decisões de hoje.")),
    "clickup": ("ClickUp", "C", "#6A4BDB", 0, "Tarefas, documentos e metas da equipe.", "https://mcp.clickup.com/mcp",
                ("Quais tarefas do ClickUp estão comigo?", "Crie uma tarefa no ClickUp com o que combinamos.")),
    "monday": ("monday.com", "m", "#C4304F", 0, "Quadros e andamento de projetos.", "https://mcp.monday.com/mcp",
               ("Como estão os projetos no monday.com?", "Adicione um item ao quadro da semana no monday.com.")),
    "airtable": ("Airtable", "A", "#1B7FB5", 0, "Bases de dados em formato de planilha.", "https://mcp.airtable.com/mcp",
                 ("Liste as bases que tenho no Airtable.", "Adicione um registro à minha base de clientes no Airtable.")),
    "atlassian": ("Jira e Confluence", "J", "#1D5FCC", 0, "Chamados, sprints e documentação.", "https://mcp.atlassian.com/v1/mcp",
                  ("Quais chamados do Jira estão comigo?", "Procure no Confluence como fazemos um lançamento.")),
    "linear": ("Linear", "L", "#4F5BC4", 0, "Chamados e ciclos de produto.", "https://mcp.linear.app/mcp",
               ("O que falta neste ciclo do Linear?", "Abra um chamado no Linear com este problema.")),
    "calcom": ("Cal.com", "C", "#3A3A3D", 0, "Links de agendamento e reservas.", "https://mcp.cal.com/mcp",
               ("Quais reuniões foram marcadas pelo Cal.com?", "Quais são os meus tipos de evento no Cal.com?")),
    "calendly": ("Calendly", "C", "#1667D9", 0, "Reuniões marcadas pelos seus links.", "https://mcp.calendly.com",
                 ("Quem marcou reunião pelo Calendly esta semana?", "Quais links de agendamento tenho no Calendly?")),
    "dropbox": ("Dropbox", "D", "#1C5FD4", 0, "Arquivos e pastas na nuvem.", "https://mcp.dropbox.com/mcp",
                ("Procure no Dropbox a última versão da apresentação.", "O que mudou no Dropbox esta semana?")),
    "granola": ("Granola", "G", "#6C7A2E", 0, "Notas e transcrições das reuniões.", "https://mcp.granola.ai/mcp",
                ("O que ficou decidido na última reunião do Granola?", "Liste as pendências das reuniões da semana no Granola.")),
    "fireflies": ("Fireflies", "F", "#8A3FC0", 0, "Transcrições e resumos de reuniões.", "https://api.fireflies.ai/mcp",
                  ("Resuma a última reunião gravada no Fireflies.", "Procure no Fireflies quando falamos de preço.")),
    "zapier": ("Zapier", "Z", "#C8480F", 0, "Ações em milhares de aplicativos que você liga no Zapier.", "https://mcp.zapier.com/api/mcp/mcp",
               ("Quais ações do Zapier estão disponíveis?", "Use o Zapier para avisar a equipe que terminei.")),
    "make": ("Make", "M", "#7A2BC4", 0, "Cenários de automação.", "https://mcp.make.com",
             ("Quais cenários tenho no Make?", "Algum cenário do Make falhou hoje?")),
    "canva": ("Canva", "C", "#1496A8", 1, "Designs, apresentações e posts.", "https://mcp.canva.com/mcp",
              ("Crie no Canva uma capa para o próximo post.", "Encontre no Canva a última apresentação da empresa.")),
    "gamma": ("Gamma", "G", "#8843B8", 1, "Apresentações, documentos e páginas.", "https://mcp.gamma.app/mcp",
              ("Crie no Gamma uma apresentação sobre este projeto.", "Transforme este resumo em um documento no Gamma.")),
    "miro": ("Miro", "M", "#A37800", 1, "Quadros para pensar em conjunto.", "https://mcp.miro.com/",
             ("Resuma o quadro do Miro da última oficina.", "Crie no Miro um diagrama deste processo.")),
    "webflow": ("Webflow", "W", "#2B55E0", 1, "Sites, páginas e conteúdo do CMS.", "https://mcp.webflow.com/mcp",
                ("Liste as páginas do meu site no Webflow.", "Crie um rascunho de artigo no CMS do Webflow.")),
    "wix": ("Wix", "W", "#2C5FD0", 1, "Sites, loja e contatos.", "https://mcp.wix.com/mcp",
            ("Quais pedidos a loja do Wix recebeu hoje?", "Liste os meus sites no Wix.")),
    "lovable": ("Lovable", "L", "#C23A6B", 1, "Aplicativos criados por conversa.", "https://mcp.lovable.dev",
                ("Quais projetos tenho no Lovable?", "Peça ao Lovable para ajustar o título da página inicial.")),
    "meta-ads": ("Anúncios da Meta", "M", "#1668D6", 2, "Campanhas do Facebook e do Instagram.", "https://mcp.facebook.com/ads",
                 ("Como foram as campanhas da Meta nesta semana?", "Qual anúncio da Meta tem o menor custo por resultado?")),
    "manychat": ("Manychat", "M", "#2F62D9", 2, "Conversas e automações no Instagram e no WhatsApp.", "https://mcp.manychat.com/mcp",
                 ("Quais automações estão ativas no Manychat?", "Quantos contatos novos entraram no Manychat esta semana?")),
    "klaviyo": ("Klaviyo", "K", "#3D3B38", 2, "E-mail, SMS e listas de clientes.", "https://mcp.klaviyo.com/mcp",
                ("Como foi a última campanha no Klaviyo?", "Quais listas tenho no Klaviyo?")),
    "semrush": ("Semrush", "S", "#C9501C", 2, "Palavras-chave, concorrentes e tráfego.", "https://mcp.semrush.com/v1/mcp",
                ("Quais palavras-chave trazem tráfego para o meu site no Semrush?", "Compare no Semrush o meu site com um concorrente.")),
    "ahrefs": ("Ahrefs", "A", "#1F5FC9", 2, "Links, palavras-chave e posição no Google.", "https://api.ahrefs.com/mcp/mcp",
               ("Quais sites apontam para o meu no Ahrefs?", "Encontre no Ahrefs temas com pouca concorrência.")),
    "intercom": ("Intercom", "I", "#2A5BD7", 2, "Conversas e atendimento de clientes.", "https://mcp.intercom.com/mcp",
                 ("Quais conversas do Intercom esperam resposta?", "Resuma as dúvidas mais comuns no Intercom.")),
    "resend": ("Resend", "R", "#3A3A3D", 2, "Envio de e-mails do seu domínio.", "https://mcp.resend.com/mcp",
               ("Algum e-mail falhou no Resend hoje?", "Quais domínios tenho no Resend?")),
    "mercado-pago": ("Mercado Pago", "MP", "#1583B8", 3, "Integração de pagamentos e documentação.", "https://mcp.mercadopago.com/mcp",
                     ("Como está a qualidade da minha integração no Mercado Pago?", "Explique com a documentação do Mercado Pago como cobrar com Pix.")),
    "stripe": ("Stripe", "S", "#5A52D6", 3, "Pagamentos, clientes e assinaturas.", "https://mcp.stripe.com/",
               ("Quanto entrou pelo Stripe neste mês?", "Quais assinaturas do Stripe estão atrasadas?")),
    "paypal": ("PayPal", "P", "#1F4F9E", 3, "Cobranças, pedidos e relatórios.", "https://mcp.paypal.com/mcp",
               ("Quais pagamentos chegaram pelo PayPal nesta semana?", "Quais faturas do PayPal estão em aberto?")),
    "github": ("GitHub", "G", "#34383D", 4, "Código, pull requests e issues.", "https://api.githubcopilot.com/mcp/",
               ("Quais pull requests esperam a minha revisão no GitHub?", "Resuma as issues abertas do meu repositório no GitHub.")),
    "supabase": ("Supabase", "S", "#1E8A5B", 4, "Banco de dados, login e arquivos.", "https://mcp.supabase.com/mcp",
                 ("Liste as tabelas do meu projeto no Supabase.", "O Supabase mostra algum alerta de segurança?")),
    "sentry": ("Sentry", "S", "#5B4585", 4, "Erros do seu aplicativo em produção.", "https://mcp.sentry.dev/mcp",
               ("Quais erros novos apareceram no Sentry hoje?", "Investigue o erro mais frequente do Sentry.")),
    "posthog": ("PostHog", "P", "#B4601A", 4, "Uso do produto, funis e experimentos.", "https://mcp.posthog.com/mcp",
                ("Quantas pessoas usaram o produto esta semana no PostHog?", "Onde as pessoas desistem no funil do PostHog?")),
    "cloudflare": ("Cloudflare", "C", "#C4640E", 4, "Workers, armazenamento e bancos.", "https://bindings.mcp.cloudflare.com/mcp",
                   ("Quais Workers tenho na Cloudflare?", "Liste os meus bancos D1 na Cloudflare.")),
    "netlify": ("Netlify", "N", "#16808C", 4, "Sites e publicações.", "https://netlify-mcp.netlify.app/mcp",
                ("A última publicação na Netlify deu certo?", "Liste os meus sites na Netlify.")),
    "railway": ("Railway", "R", "#74439E", 4, "Serviços, bancos e registros.", "https://mcp.railway.com/mcp",
                ("Os meus serviços na Railway estão no ar?", "Mostre os últimos erros da Railway.")),
    "neon": ("Neon", "N", "#1B8560", 4, "Bancos Postgres na nuvem.", "https://mcp.neon.tech/mcp",
             ("Liste os meus projetos no Neon.", "Quais consultas estão lentas no Neon?")),
    "hugging-face": ("Hugging Face", "H", "#A87B00", 4, "Modelos, bases de dados e Spaces.", "https://huggingface.co/mcp",
                     ("Encontre no Hugging Face um modelo pequeno para português.", "Procure no Hugging Face bases de dados sobre saúde.")),
}

# A Google client belongs to the person and serves the three services. The permissions are the smallest that Google lists.
SCOPES = {
    "gmail": [GOOGLE + "gmail.readonly", GOOGLE + "gmail.compose"],
    "google-agenda": [GOOGLE + "calendar.calendarlist.readonly", GOOGLE + "calendar.events.freebusy", GOOGLE + "calendar.events.readonly", GOOGLE + "calendar.events"],
    "google-drive": [GOOGLE + "drive.readonly", GOOGLE + "drive.file"],
}
GOOGLE_SETUP = "https://console.cloud.google.com/auth/overview/personal?apis=ws,wsmcp,tasksmcp&clientType=desktop&isAgent=true"
KEYS = {"github": "https://github.com/settings/personal-access-tokens/new"}
# They move or spend money: each change is confirmed, with no way to allow it for good.
MONEY = {"stripe", "paypal", "mercado-pago", "meta-ads"}


def kind(service):
    return "google" if service in SCOPES else "key" if service in KEYS else "login"
