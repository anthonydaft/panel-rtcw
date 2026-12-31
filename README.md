# Panel RTCW 2.2.1

Panel de administración en español para servidores de **RealRTCW Coop**, del **multijugador de Return to Castle Wolfenstein** y de **Wolfenstein: Enemy Territory**: opciones, mapas, trucos, contraseñas, bots, terminal y contenido descargado, todo con botones.

## Requisitos
- Windows 10 u 11 de 64 bits.
- Los juegos que quieras administrar: RealRTCW con Return to Castle Wolfenstein (Steam o GOG) y, si quieres, [Enemy Territory](https://store.steampowered.com/app/1873030/), que es gratis. El panel **no incluye** ningún archivo de los juegos: lee las fotos y los sonidos de tu propia copia.

![Página de bots del panel](imagenes/bots.png)

## Instalar
Descarga `PanelRTCW-Instalador-2.2.1.exe` desde la sección [Releases](../../releases/latest) y ábrelo. No pide permisos de administrador y el instalador no descarga nada. Se quita desde *Configuración > Aplicaciones*.

El archivo no tiene firma digital, así que Windows puede avisar de "editor desconocido": pulsa **Más información > Ejecutar de todas formas**. Puedes comprobar que es el original comparando su SHA-256 con el de la página de la versión.

Instalación sin ventanas: `PanelRTCW-Instalador-2.2.1.exe /silencioso /carpeta="C:\Ruta" /sinescritorio`

## Qué hace
- Enciende, detiene y reinicia el servidor, con la terminal integrada y comandos en tiempo real.
- Varios servidores a la vez, del mismo juego o de distintos: la página Servidores tiene un tablero para cada uno con sus jugadores, ping, tiempo encendido, memoria y puerto. Cada perfil es un servidor, con su carpeta, sus baneos y su terminal.
- Mapa en vivo en los tres juegos (en Enemy Territory, con ET: Legacy): el plano del mapa con cada jugador, bot o enemigo como un punto brillante que se mueve en tiempo real, con pisos, acercamiento y seguimiento. Los planos se dibujan desde tus propios archivos del juego.
- Mapas con foto, y detección automática de los que descargues (`.pk3`, mods y Steam Workshop).
- Trucos, contraseñas, baneos, reglas, dificultad y perfiles.
- Cuchillos como en RealRTCW en el servidor coop: se lanzan con el disparo alterno, recto y girando, y matan de uno a la tropa normal. Los demás jugadores no instalan nada.
- Torretas MG42 del coop que no se rompen y se usan también con un arma de mira, y el truco "Armas normales": sin miras, explosivos ni objetos de misión.
- Imagen más clara para el motor gráfico moderno.
- Bots, modos y rotación de mapas en el multijugador.
- Enemy Territory: servidor de [ET: Legacy](https://www.etlegacy.com) (con bots) o el original de Steam, campañas y descarga rápida para quien entra. El panel descarga ET: Legacy de su web oficial solo si se lo pides, y comprueba su huella. "Entrar a jugar" abre el juego de Steam o ET: Legacy, con tus ajustes de imagen, sonido y teclas.
- La descarga rápida de Enemy Territory abre un puerto web (27960 TCP) mientras ese servidor está encendido. Solo entrega los `.pk3` que usa la partida, nunca los del juego original ni otros archivos, y se puede apagar en *Red y rendimiento*.
- Se adapta a pantallas pequeñas y a carpetas con acentos o de solo lectura, y avisa si falta o está dañado un `.pk3`.
- Buscador con todos los comandos y variables que lista el motor, explicados en español.

![Página de trucos del panel](imagenes/trucos.png)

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
