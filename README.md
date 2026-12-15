# TrueMastersReconstruction

Proyecto Unity de reconstrucción de un juego de combate. El desarrollo se centra en partidas locales para Windows; sigue en progreso.

## Abrir en Unity Hub

1. Instala **Unity 6000.6.5f1** y el módulo de compilación para Windows.
2. Clona este repositorio.
3. En Unity Hub, selecciona **Add / Añadir proyecto desde disco** y elige la carpeta **UnityProject**, que contiene `Assets`, `Packages` y `ProjectSettings`.
4. Espera la importación inicial y abre `Assets/Scenes/DesarrolladoPor.unity` para iniciar desde la escena de arranque.

## Multijugador LAN en Windows

Descarga la [última compilación de Windows x64](https://github.com/JoseDMG1/TrueMastersReconstruction/releases/latest) y extrae el ZIP. Abre `TrueMastersOffline.exe` desde la carpeta extraída.

1. En dos equipos conectados a la misma red local, abre la misma versión del juego y entra en **2 Players → Local LAN**.
2. En un equipo pulsa **Crear una sala**, abajo en el centro. En el otro pulsa **Unirse** junto al nombre del equipo anfitrión. No se pide clave ni dirección IP.
3. Cada jugador elige su personaje. El anfitrión puede cambiar el mapa, la velocidad (lenta, normal o rápida) y el límite de tiempo (3, 5, 7 o 9 minutos). Ambos ven los ajustes. Pulsa **Listo** en ambos equipos para empezar. Cada uno tiene su cámara y usa su configuración de jugador 1.

Solo se anuncian las salas con una plaza libre. La lista se actualiza automáticamente. Si una sala no aparece, comprueba que los dos equipos estén en la misma subred IPv4, que el router permita la comunicación entre dispositivos y que el firewall permita el juego en redes privadas. El descubrimiento usa difusión UDP en el puerto 47777. La partida usa TCP en el puerto 7777 o un puerto libre si está ocupado.

Durante el combate, abre el menú con la **X** superior derecha y pulsa el botón de selección de personaje. Esto confirma tu intención de volver a elegir. El rival recibe una solicitud en la esquina inferior derecha. Si acepta, ambos vuelven a elegir en la misma sala, con los ajustes anteriores y los dos estados de **Listo** reiniciados. Si rechaza o pasan 15 segundos sin respuesta, la partida continúa.

Al terminar una batalla LAN, **Volver a jugar** inicia una revancha con los mismos personajes, mapa, velocidad y límite de tiempo cuando ambos jugadores pulsan el botón. **Volver a elegir personajes** lleva a ambos a la selección en la misma sala en cuanto lo pulsa uno de los dos. **Volver al menú principal** cierra la conexión con el rival.

El anfitrión calcula el combate y envía posiciones, animaciones, daño, marcador y tiempo. El límite se mide en minutos reales con cualquier velocidad. El menú de pausa no detiene la partida. Al salir un jugador, el otro puede volver al menú.

Para probar con dos procesos en un mismo PC, ejecuta `Tools/Run-LanProbe.ps1` con la compilación de desarrollo de Windows. Guarda registros y capturas en `Evidence/`. La prueba simula movimiento y ataque por LAN, rechaza una solicitud y acepta otra en sentido contrario. Verifica que la misma conexión permita pasar de una partida rápida de 5 minutos a una lenta de 7. En la segunda partida modifica daño y marcador y acorta el reloj para comprobar el resultado.

## Controles de escritorio

| Acción | Predeterminados | Alternativos |
| --- | --- | --- |
| Movimiento | Flechas | WASD |
| Ataque normal | Z | Clic izquierdo |
| Esquivar / escudo / salto según el personaje | X | Espacio |
| Activar súper | C | Clic derecho |

La opción de controles alternativos está en los ajustes. Los cambios más recientes incluyen la corrección del icono del ojo, los fondos del HUD y el engranaje de ajustes.

## Contenido

- `UnityProject/`: proyecto editable, recursos y configuración de Unity.
- `Tools/`: herramientas de reconstrucción, compilación y diagnóstico.
- `Knowledge/`: documentación técnica y alcance de las verificaciones.
- `HANDOFF.md`: historial de trabajo y tareas pendientes; algunas secciones describen versiones anteriores.

Las compilaciones descargables se distribuyen en GitHub Releases. El árbol de código excluye las cachés de Unity, las compilaciones, las copias de respaldo, los paquetes originales, los vídeos de referencia y las evidencias locales. Los identificadores de servicios externos se eliminan de esta copia pública.

## Estado y alcance

La compilación de Windows pasó la prueba LAN con dos procesos en un mismo PC y la prueba de selección local con pantalla dividida. La prueba LAN cubre el descubrimiento de la sala, la entrada, la selección, el movimiento y ataque del invitado, el marcador, el resultado y la vuelta al menú. Quedan por verificar dos equipos físicos y sus controles. Los efectos de los ataques se reproducen localmente y pueden variar entre equipos. Los servicios de juego por Internet siguen incompletos.

Este repositorio no concede una licencia adicional sobre recursos, marcas ni dependencias de terceros. Sus derechos y licencias siguen perteneciendo a sus respectivos titulares.
