import { t } from '../lang'

/** What the app really does. Change it together with the app, and have a lawyer read it before using real data. */
export const PrivacyPage = () => <article className="document">
  <h1>{t`Privacidade`}</h1>
  <section><h2>{t`Que dados guardamos`}</h2>
    <p>{t`O nome, o NIF, o e-mail e o telefone de cada pessoa, e o que diz respeito às suas frações: quotas, pagamentos, dívidas, presenças e votos nas assembleias, ocorrências, pedidos e processos. Guardamos também quem alterou cada registo e quando.`}</p></section>
  <section><h2>{t`Para que servem`}</h2>
    <p>{t`Para administrar o condomínio: cobrar quotas, convocar assembleias, prestar contas e cumprir a lei. O Condomix não mostra publicidade nem usa os dados para outros fins.`}</p></section>
  <section><h2>{t`Quem é responsável`}</h2>
    <p>{t`A administração do seu condomínio decide que dados regista e responde aos seus pedidos. O Condomix é o programa que ela usa.`}</p></section>
  <section><h2>{t`Quem os vê`}</h2>
    <p>{t`A administração vê todos os dados. Os outros condóminos só veem o que está nas atas, nas contas do prédio, nos processos que lhes são comunicados e nos documentos partilhados com todos. Cada empresa de administração só vê os seus condomínios. Quando o Condomix envia e-mails, o nome, o endereço e o texto passam pela Brevo, a empresa que os entrega.`}</p></section>
  <section><h2>{t`Durante quanto tempo`}</h2>
    <p>{t`Quando deixa de ser proprietário, pode pedir à administração que apague o seu e-mail, o telefone e a conta. O nome, o NIF e os registos do condomínio ficam, porque a administração tem de guardar os documentos do condomínio (Código Civil, artigo 1436.º). As cópias de segurança podem ter os dados apagados durante mais algum tempo.`}</p></section>
  <section><h2>{t`Os seus direitos`}</h2>
    <p>{t`Pode ver, corrigir e receber uma cópia dos seus dados, e pedir que sejam apagados ou que deixem de ser usados. Se tem conta, descarregue a cópia na página Conta. Para o resto, fale com a administração.`}</p>
    <p>{t`Se não ficar satisfeito com a resposta, pode apresentar queixa à `}<a href="https://www.cnpd.pt" target="_blank" rel="noreferrer">{t`Comissão Nacional de Proteção de Dados`}</a>.</p></section>
  <section><h2>{t`Cookies`}</h2>
    <p>{t`Só usamos os cookies necessários para entrar e para manter a sua sessão aberta, até 14 dias. Se entrar com uma chave de acesso, a impressão digital ou o rosto nunca saem do seu dispositivo.`}</p></section>
</article>
