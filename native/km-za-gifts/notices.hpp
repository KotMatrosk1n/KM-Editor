// SPDX-License-Identifier: GPL-3.0-only
#pragma once

namespace {
// Same order as the game's Mystery Gift translation slots. Keep the lines
// short enough for T_notice_00. The game uses LF inside its UTF-16 strings.
struct Notices {
    char16_t bag[96];
    char16_t money[96];
    char16_t owned[64];
    char16_t oversized[96];
};
constexpr Notices notices[] = {
    {u"どうぐを　これ以上　持てません。\nバッグを　整理してから　もう一度　お試しください。",
     u"おこづかいを　これ以上　持てません。\n少し　使ってから　もう一度　お試しください。",
     u"すでに　持っているものが　含まれています。",
     u"この贈り物の　どうぐの数は\n持てる数の　上限を　超えています。"},
    {u"This gift would put you over the item limit.\nUse or sell some of this item, then try again.",
     u"You can’t carry that much money.\nSpend some money, then try again.",
     u"You already own this item.",
     u"This gift contains more of this item\nthan you can ever carry."},
    {u"Tu ne peux pas porter autant d’objets.\nFais de la place dans ton Sac et réessaie.",
     u"Tu ne peux pas avoir autant d’argent.\nDépense un peu d’argent et réessaie.",
     u"Tu possèdes déjà un des objets de ce cadeau.",
     u"Ce cadeau contient plus d’exemplaires de cet\nobjet que tu ne peux en transporter."},
    {u"Non puoi portare così tanti strumenti.\nFai spazio nella Borsa e riprova.",
     u"Non puoi avere così tanti soldi.\nSpendine un po’ e riprova.",
     u"Hai già uno degli oggetti di questo dono.",
     u"Questo dono contiene più esemplari di questo\nstrumento di quanti ne puoi portare."},
    {u"Du kannst nicht so viele Exemplare tragen.\nSchaffe Platz im Beutel und versuche es erneut.",
     u"Du kannst nicht so viel Geld tragen.\nGib etwas Geld aus und versuche es erneut.",
     u"Du besitzt bereits etwas aus diesem Geschenk.",
     u"Dieses Geschenk enthält mehr Exemplare dieses\nItems, als du tragen kannst."},
    {u"No puedes llevar tantos objetos.\nHaz sitio en la Bolsa y vuelve a intentarlo.",
     u"No puedes llevar tanto dinero.\nGasta algo de dinero y vuelve a intentarlo.",
     u"Ya tienes uno de los objetos de este regalo.",
     u"Este regalo contiene más unidades de este\nobjeto de las que puedes llevar."},
    {u"도구를 더 이상 지닐 수 없습니다.\n가방을 정리한 후 다시 시도해 주세요.",
     u"돈을 더 이상 지닐 수 없습니다.\n돈을 조금 쓴 후 다시 시도해 주세요.",
     u"선물에 이미 가지고 있는 물건이 포함되어 있습니다.",
     u"이 선물에 포함된 도구의 수가\n소지할 수 있는 최대 수량을 초과합니다."},
    {u"无法携带这么多道具。\n请整理背包后再试。",
     u"无法携带这么多钱。\n请花掉一些钱后再试。",
     u"礼物中有你已经拥有的物品。",
     u"礼物中的这种道具超过了携带上限。"},
    {u"無法攜帶這麼多道具。\n請整理包包後再試一次。",
     u"無法攜帶這麼多錢。\n請花掉一些錢後再試一次。",
     u"禮物中有你已經擁有的物品。",
     u"禮物中的這種道具超過了攜帶上限。"},
    {u"No puedes llevar tantos objetos.\nHaz espacio en la Bolsa y vuelve a intentarlo.",
     u"No puedes llevar tanto dinero.\nGasta algo de dinero y vuelve a intentarlo.",
     u"Ya tienes uno de los objetos de este regalo.",
     u"Este regalo contiene más unidades de este\nobjeto de las que puedes llevar."},
};
}
