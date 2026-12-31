-- Panel RTCW: mapa en vivo de Enemy Territory (ET: Legacy) y del multijugador de RTCW con bots (Omni-bot).
-- Cinco veces por segundo, y solo mientras alguien mira el mapa en el panel, escribe dónde está cada jugador
-- en un archivo de texto de la carpeta del servidor. No cambia nada de la partida.
-- Una línea por jugador: tipo, número, equipo, salud, giro, x, y, z, clase y nombre. "FIN" = archivo completo.
local proximo = 0
local rtcw = false      -- Omni-bot de RTCW no expone los mismos campos que ET: Legacy

local function numero(i, campo) return tonumber(et.gentity_get(i, campo)) or 0 end
local function bit(n, b) return math.floor(n / b) % 2 == 1 end

function et_InitGame()
	if et.RegisterModname then et.RegisterModname("panel_mapa") end
	rtcw = et.trap_Cvar_Get("gamename") == "omnibot"
end

function et_RunFrame(ahora)
	if ahora < proximo and proximo - ahora <= 500 then return end
	if et.trap_Cvar_Get("g_panelMap") ~= "1" then proximo = ahora + 500; return end
	proximo = ahora + 200
	local t = { "PANELMAPA " .. et.trap_Cvar_Get("mapname") .. " " .. ahora }
	for i = 0, tonumber(et.trap_Cvar_Get("sv_maxclients")) - 1 do
		if numero(i, "pers.connected") == 2 then
			local o, a = et.gentity_get(i, "ps.origin"), nil
			local salud = math.max(0, numero(i, "health"))
			if rtcw then
				a = et.gentity_get(i, "s.apos").trBase
				-- Quien acaba de entrar espera la oleada con salud pero como cuerpo caído (CONTENTS_CORPSE). No sirve
				-- "sess.spectatorState": el juego lo cambia al morir y no lo repone al reaparecer.
				if numero(i, "r.contents") == 67108864 then salud = 0 end
			else
				a = et.gentity_get(i, "ps.viewangles")
				if bit(numero(i, "ps.pm_flags"), 16384) then salud = 0 end   -- eligiendo equipo o esperando
			end
			if salud == 0 then o = et.gentity_get(i, "r.currentOrigin") or o end   -- donde cayó, no donde mira mientras espera
			local bot = bit(numero(i, "r.svFlags"), 8)
			t[#t + 1] = string.format("%s %d %d %d %d %d %d %d %d %s", bot and "B" or "J", i, numero(i, "sess.sessionTeam"), salud,
				math.floor(a[2]), math.floor(o[1]), math.floor(o[2]), math.floor(o[3]), numero(i, "sess.playerType"), et.gentity_get(i, "pers.netname"))
		end
	end
	t[#t + 1] = "FIN\n"
	local f = et.trap_FS_FOpenFile("panel_mapa.txt", et.FS_WRITE)
	local s = table.concat(t, "\n")
	et.trap_FS_Write(s, string.len(s), f)
	et.trap_FS_FCloseFile(f)
end
