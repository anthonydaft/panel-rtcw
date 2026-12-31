# Panel RTCW 1.0.3

Panel de administración en español para servidores de **RealRTCW Coop** y del **multijugador de Return to Castle Wolfenstein**: opciones, mapas, trucos, contraseñas, bots, terminal y contenido descargado, todo con botones.

## Requisitos
- Windows 10 u 11 de 64 bits.
- RealRTCW y Return to Castle Wolfenstein instalados (Steam o GOG). El panel **no incluye** ningún archivo de los juegos: lee las fotos y los sonidos de tu propia copia.

![Página de bots del panel](imagenes/bots.png)

## Instalar
Descarga `PanelRTCW-Instalador-1.0.3.exe` desde la sección [Releases](../../releases/latest) y ábrelo. No pide permisos de administrador ni descarga nada. Se quita desde *Configuración > Aplicaciones*.

El archivo no tiene firma digital, así que Windows puede avisar de "editor desconocido": pulsa **Más información > Ejecutar de todas formas**. Puedes comprobar que es el original comparando su SHA-256 con el de la página de la versión.

Instalación sin ventanas: `PanelRTCW-Instalador-1.0.3.exe /silencioso /carpeta="C:\Ruta" /sinescritorio`

## Qué hace
- Enciende, detiene y reinicia el servidor, con la terminal integrada y comandos en tiempo real.
- Mapas con foto, y detección automática de los que descargues (`.pk3`, mods y Steam Workshop).
- Trucos, contraseñas, baneos, reglas, dificultad y perfiles.
- Cuchillos como en RealRTCW en el servidor coop: se lanzan con el disparo alterno, recto y girando, y matan de uno a la tropa normal. Los demás jugadores no instalan nada.
- Imagen más clara para el motor gráfico moderno.
- Bots, modos y rotación de mapas en el multijugador.
- Se adapta a pantallas pequeñas y a carpetas con acentos o de solo lectura, y avisa si falta o está dañado un `.pk3`.
- Buscador con todos los comandos y variables que lista el motor, explicados en español.

![Página de trucos del panel](imagenes/trucos.png)

## Compilar
Con el SDK de .NET 10 en Windows:

    powershell -ExecutionPolicy Bypass -File instalador\crear.ps1

El lanzamiento de cuchillos es la lógica del servidor (`qagame`) de [RealRTCW-Coop](https://github.com/wolfetplayer/RealRTCW-Coop) (commit `9bc5397`) con el lanzamiento de [RealRTCW](https://github.com/wolfetplayer/RealRTCW). Su código completo está en `daga/fuente`, con los cambios marcados "Panel RTCW", y se compila con `daga\compilar.bat` (Visual Studio 2022 con C++).

Pruebas: `pruebas\probar.bat` (añade `--motor`, `--juego`, `--estres`, `--mapas` o `--anadidos`).

## Licencia
Copyright (C) 2026 Anthonydaft

Este programa es software libre: puedes redistribuirlo o modificarlo bajo los términos de la Licencia Pública General de GNU publicada por la Free Software Foundation, versión 3 o (a tu elección) cualquier versión posterior.

Se distribuye con la esperanza de que sea útil, pero **SIN NINGUNA GARANTÍA**, ni siquiera la garantía implícita de COMERCIABILIDAD o IDONEIDAD PARA UN PROPÓSITO PARTICULAR. Consulta el archivo `LICENSE` para más detalles.

Permiso adicional según la sección 7 de la GPL versión 3: puedes combinar este programa con los componentes de Microsoft .NET y distribuir el resultado, aunque esos componentes tengan otra licencia.

La carpeta `daga` deriva de RealRTCW, RealRTCW-Coop e iortcw, con copyright de id Software LLC y sus colaboradores: GPL versión 3 con los términos adicionales de `daga/COPYING.txt`.

Los avisos de los componentes de terceros están en `AVISOS.txt`.

Return to Castle Wolfenstein y Wolfenstein son marcas de sus dueños. Este proyecto es independiente: no está hecho, respaldado ni patrocinado por id Software, Bethesda, ZeniMax, Activision ni los autores de RealRTCW.
