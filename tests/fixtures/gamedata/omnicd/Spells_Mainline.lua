local E, L, C = select(2, ...):unpack()



E.spell_db = {
	["DRUID"] = {
		{ ["class"]="DRUID",["type"]="defensive",["buff"]=22812,["duration"]={[104]=45,["default"]=60},["name"]="Barkskin",["icon"]=136097,["spellID"]=22812, },
		{ ["class"]="DRUID",["type"]="externalDefensive",["buff"]=102342,["spec"]=true,["name"]="Ironbark",["duration"]=90,["icon"]=572025,["spellID"]=102342, },
		{ ["class"]="DRUID",["type"]="defensive",["buff"]=61336,["spec"]=true,["name"]="Survival Instincts",["charges"]=1,["duration"]=180,["icon"]=236169,["spellID"]=61336, },
	},
	["PALADIN"] = {
		{ ["class"]="PALADIN",["type"]="offensive",["buff"]=31884,["spec"]=true,["name"]="Avenging Wrath",["duration"]={[70]=60,["default"]=120},["icon"]=135875,["spellID"]=31884,["talent"]={216331,231895,389539,458359},
		disabledSpec={[65]={arena=true,pvp=true,party=true,raid=true,scenario=true,none=true}} },

		{ ["class"]="PALADIN",["type"]="heal",["buff"]=31884,["spec"]=31884,["name"]="Avenging Wrath",["duration"]=120,["icon"]=135875,["spellID"]=384376,["talent"]={216331,231895,389539,458359},
		disabledSpec={[66]={arena=true,pvp=true,party=true,raid=true,scenario=true,none=true},[70]={arena=true,pvp=true,party=true,raid=true,scenario=true,none=true}} },
		{ ["class"]="PALADIN",["type"]="externalDefensive",["buff"]=6940,["spec"]=true,["name"]="Blessing of Sacrifice",["charges"]=1,["duration"]=120,["icon"]=135966,["spellID"]=6940,["talent"]=199452, },
	},
	["PRIEST"] = {
		{ ["class"]="PRIEST",["type"]="externalDefensive",["buff"]=33206,["spec"]=true,["name"]="Pain Suppression",["duration"]=180,["icon"]=135936,["spellID"]=33206, },
	},
	["SHAMAN"] = {
		{ ["class"]="SHAMAN",["type"]="offensive",["buff"]=2825,["name"]="Bloodlust",["duration"]=300,["icon"]=136012,["spellID"]=2825,["pve"]=true,["talent"]=193876, },
		{ ["class"]="SHAMAN",["type"]="raidDefensive",["buff"]=108280,["spec"]=true,["name"]="Healing Tide Totem",["duration"]=180,["icon"]=538569,["spellID"]=108280, },
		{ ["class"]="SHAMAN",["type"]="raidDefensive",["buff"]=98008,["spec"]=true,["name"]="Spirit Link Totem",["charges"]=1,["duration"]=180,["icon"]=237586,["spellID"]=98008, },
		{ ["class"]="SHAMAN",["type"]="defensive",["buff"]=108271,["spec"]=true,["name"]="Astral Shift",["duration"]=120,["icon"]=538565,["spellID"]=108271, },
		{ ["class"]="SHAMAN",["type"]="interrupt",["buff"]=57994,["spec"]=true,["name"]="Wind Shear",["duration"]=12,["icon"]=136018,["spellID"]=57994, },
		{ ["class"]="SHAMAN",["type"]="dispel",["buff"]=77130,["spec"]=264,["name"]="Purify Spirit",["duration"]=8,["icon"]=236288,["spellID"]=77130, },
		{ ["class"]="SHAMAN",["type"]="dispel",["buff"]=383013,["spec"]=true,["name"]="Poison Cleansing Totem",["duration"]=120,["icon"]=136070,["spellID"]=383013, },
		{ ["class"]="SHAMAN",["type"]="aoeCC",["buff"]=192058,["spec"]=true,["name"]="Capacitor Totem",["duration"]=60,["icon"]=136013,["spellID"]=192058, },
		{ ["class"]="SHAMAN",["type"]="heal",["buff"]=5394,["spec"]=true,["name"]="Healing Stream Totem",["duration"]=30,["icon"]=135127,["spellID"]=5394,["talent"]=157153, },
	},
	["WARRIOR"] = {
		{ ["class"]="WARRIOR",["type"]="raidDefensive",["buff"]=97463,["spec"]=true,["name"]="Rallying Cry",["duration"]=180,["icon"]=132351,["spellID"]=97462, },
	},
	["PVPTRINKET"] = {
		--[[ XXX Do not edit this! ]]
		{ ["class"]="PVPTRINKET",["type"]="pvptrinket",["name"]="Gladiator's Medallion",["buff"]=336126,["duration"]=E.HEALER_SPEC,["icon"]=1322720,["spellID"]=336126,["item"]=181333, },
	},
}
