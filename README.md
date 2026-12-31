# Panel RTCW 2.2.1

**Tus servidores de Wolfenstein, con botones en vez de `.bat` y `.cfg`.** Panel en español para Windows que enciende, configura y vigila servidores de **RealRTCW Coop**, del **multijugador de Return to Castle Wolfenstein** y de **Wolfenstein: Enemy Territory**.

### [Descargar la última versión](../../releases/latest)

Gratis, libre (GPL v3) y sin que tus amigos instalen nada.

![Mapa en vivo: el desembarco de Beach Invasion, con cada jugador como un punto que se mueve](imagenes/mapa-en-vivo.gif)

*El mapa en vivo durante una partida real con bots: los Aliados, en azul, desembarcan; el Eje, en rojo, defiende los búnkeres.*

## Por qué vale la pena

| A mano | Con el panel |
|---|---|
| Editar `.cfg` y recordar cientos de variables | Botones y casillas explicados en español |
| Una ventana negra por cada servidor | Un tablero con todos: jugadores, ping, memoria y puerto |
| No saber dónde está cada uno | El mapa en vivo, en tiempo real |
| Buscar el nombre técnico de cada mapa | Mapas con su foto: un clic y se cambia |
| Dos servidores que chocan por el puerto | El panel les da carpeta y puerto propios |
| Escribir `give`, `god` o `noclip` en la consola | Un botón o una tecla para cada truco |

## Míralo por dentro

### Varios servidores a la vez
De los tres juegos y todos juntos. Cada perfil es un servidor, con su carpeta, sus baneos y su terminal. Si uno se cae, se vuelve a abrir solo.

![Tablero con los tres juegos encendidos a la vez](imagenes/servidores.jpg)

### Mapa en vivo
Dónde está cada jugador, bot o enemigo, hacia dónde mira y cuánta salud le queda. Acerca con la rueda, arrastra o haz clic en alguien para seguirlo. Los planos se dibujan desde tus propios archivos del juego.

En el coop, **Por pisos** quita los techos y resalta el nivel donde está el jugador:

![Mapa en vivo del coop, con el piso del jugador resaltado](imagenes/mapa_coop.jpg)

En Enemy Territory usa el mapa del propio juego (necesita ET: Legacy):

![Mapa en vivo de Enemy Territory en Siwa Oasis](imagenes/mapa_et.jpg)

Y en el multijugador, con bots o sin ellos:

![Mapa en vivo del multijugador en Beach Invasion](imagenes/mapa_multi.jpg)

### Mapas con foto
Los de la campaña, los de *Cursed Sands* y los que descargues: detecta solo los `.pk3`, los mods y el Steam Workshop, y te avisa de lo nuevo.

![Página de mapas con sus fotos](imagenes/mapas.jpg)

### Reglas a tu gusto
Vidas, fuego amigo, dificultad, cantidad de enemigos... y dos cosas que el coop no trae:
- **Cuchillos como en RealRTCW:** se lanzan con el disparo alterno, rectos y girando, y matan de uno a la tropa normal.
- **Torretas MG42 siempre listas:** no se rompen y se usan también con un arma de mira en la mano.

![Página de reglas del coop](imagenes/reglas.jpg)

### Trucos con un botón
Modo dios, atravesar paredes, todas las armas o solo las normales. También puedes asignarles teclas.

![Página de trucos](imagenes/trucos.jpg)

### Bots
Cantidad y dificultad, para el multijugador y para Enemy Territory.

![Página de bots del multijugador](imagenes/bots.jpg)

### Todos los comandos, en español
La lista completa que da el motor, con buscador y explicaciones. Y siempre a mano, la terminal, para escribir lo que quieras en tiempo real.

![Buscador de comandos y variables](imagenes/comandos.jpg)

### Y además
- **Entrar a jugar:** abre el juego y te mete en tu servidor, con tus ajustes y teclas.
- Contraseñas, baneos, mensajes y expulsiones desde el panel.
- Enemy Territory con [ET: Legacy](https://www.etlegacy.com) (con bots) o con el servidor original de Steam, campañas y descarga rápida para quien entra. El panel baja ET: Legacy de su web oficial solo si se lo pides, y comprueba su huella.
- Imagen más clara para el motor gráfico moderno.
- Se adapta a pantallas pequeñas y a carpetas con acentos o de solo lectura, y avisa si falta o está dañado un `.pk3`.

## Requisitos
- Windows 10 u 11 de 64 bits. Se ha probado en Windows 10; en Windows 11 todavía no.
- Los juegos que quieras administrar: RealRTCW con Return to Castle Wolfenstein (Steam o GOG) y, si quieres, [Enemy Territory](https://store.steampowered.com/app/1873030/), que es gratis. El panel **no incluye** ningún archivo de los juegos: lee las fotos y los sonidos de tu propia copia.

## Instalar
Descarga `PanelRTCW-Instalador-2.2.1.exe` desde la sección [Releases](../../releases/latest) y ábrelo. No pide permisos de administrador y el instalador no descarga nada. Se quita desde *Configuración > Aplicaciones*.

El archivo no tiene firma digital, así que Windows puede avisar de "editor desconocido": pulsa **Más información > Ejecutar de todas formas**. Puedes comprobar que es el original comparando su SHA-256 con el de la página de la versión.

Instalación sin ventanas: `PanelRTCW-Instalador-2.2.1.exe /silencioso /carpeta="C:\Ruta" /sinescritorio`

## Jugar por internet
Cada servidor necesita su puerto UDP abierto en tu router, o un túnel o VPN. La descarga rápida de Enemy Territory usa además un puerto web (27960 TCP) mientras ese servidor está encendido: solo entrega los `.pk3` que usa la partida, nunca los del juego original ni otros archivos, y se puede apagar en *Red y rendimiento*.

## Compilar
Con el SDK de .NET 10 en Windows:

    powershell -ExecutionPolicy Bypass -File instalador\crear.ps1

Los cuchillos, las torretas, "Armas normales" y el mapa en vivo del coop son la lógica del servidor (`qagame`) de [RealRTCW-Coop](https://github.com/wolfetplayer/RealRTCW-Coop) (commit `9bc5397`) con el lanzamiento de [RealRTCW](https://github.com/wolfetplayer/RealRTCW) y los cambios del panel. Su código completo está en `daga/fuente`, con los cambios marcados "Panel RTCW", y se compila con `daga\compilar.bat` (Visual Studio 2022 con C++).

Las pruebas de Enemy Territory que abren el juego usan copias, indicadas en `PANELRTCW_ET`, `PANELRTCW_ETL` y `PANELCOOP_PRUEBA`.

Pruebas: `pruebas\probar.bat` (añade `--varios`, `--vivo`, `--planos`, `--et`, `--motor`, `--juego`, `--estres`, `--mapas` o `--anadidos`).

## Licencia
Copyright (C) 2026 Anthonydaft

Este programa es software libre: puedes redistribuirlo o modificarlo bajo los términos de la Licencia Pública General de GNU publicada por la Free Software Foundation, versión 3 o (a tu elección) cualquier versión posterior.

Se distribuye con la esperanza de que sea útil, pero **SIN NINGUNA GARANTÍA**, ni siquiera la garantía implícita de COMERCIABILIDAD o IDONEIDAD PARA UN PROPÓSITO PARTICULAR. Consulta el archivo `LICENSE` para más detalles.

Permiso adicional según la sección 7 de la GPL versión 3: puedes combinar este programa con los componentes de Microsoft .NET y distribuir el resultado, aunque esos componentes tengan otra licencia.

El mapa en vivo del multijugador sin bots usa la lógica de [iortcw](https://github.com/iortcw/iortcw) (carpeta `MP`, commit `6cbc480`, la versión que trae RealRTCW) con ese único cambio: su código y cómo compilarla están en `multi`. Con bots usa la variante de Omni-bot con guiones que ya trae el juego.

La carpeta `multi` deriva de iortcw, con copyright de id Software LLC y sus colaboradores: GPL versión 3 con los términos adicionales de `multi/COPYING.txt`.

La carpeta `daga` deriva de RealRTCW, RealRTCW-Coop e iortcw, con copyright de id Software LLC y sus colaboradores: GPL versión 3 con los términos adicionales de `daga/COPYING.txt`.

Los avisos de los componentes de terceros están en `AVISOS.txt`.

Return to Castle Wolfenstein y Wolfenstein son marcas de sus dueños. Este proyecto es independiente: no está hecho, respaldado ni patrocinado por id Software, Bethesda, ZeniMax, Activision ni los autores de RealRTCW.
