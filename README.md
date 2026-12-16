# Pulso

[Descargar Pulso.exe](https://github.com/it557/Pulso/releases/latest/download/Pulso.exe) · [Versiones y SHA-256](https://github.com/it557/Pulso/releases)

Aplicación portable de Windows para gestionar perfiles de energía, consultar la batería y revisar el consumo de memoria. El control de ventilación es experimental y específico de hardware. El ejecutable se distribuye sin firma digital.

Cada envío a main inicia una compilación en GitHub Actions y, si termina correctamente, publica el ejecutable con su suma SHA-256. El flujo también se puede lanzar manualmente desde main.

## Primeros pasos

Abre Pulso.exe en Windows 11 x64. Usa .NET Framework y powercfg. Puedes copiar el ejecutable a otro equipo. El escaneo consulta las opciones del plan activo sin modificarlo. Los datos del pie muestran corriente/batería en ese orden. Que Windows acepte un ajuste no demuestra que el firmware lo respete.

1. Selecciona un perfil para editarlo. Guarda antes de cambiar de pestaña si quieres conservar los cambios. Valores iniciales recupera los valores propuestos en el editor.
2. Guardar perfil escribe en Pulso.Datos junto al ejecutable. Usa una carpeta con permiso de escritura. Para llevar también los perfiles personalizados copia esa carpeta con el EXE. Las referencias a planes se separan por nombre de equipo. Aplicar ajustes de CPU también guarda, duplica el plan de origen, configura ambas fuentes, comprueba los valores y activa la copia. Pulso puede retirar su copia anterior al aplicar otra. Evita personalizar esas copias desde otras aplicaciones.
3. Volver al original reactiva el plan de partida. También puedes elegirlo en Planes de Windows. Los planes permanecen activos al cerrar Pulso.

Económico desactiva el turbo y limita el estado máximo al 70 % con corriente y al 50 % en batería. Equilibrado admite turbo y reduce el mínimo al 5 %. Rendimiento con corriente pide estados del 100 %, preferencia de ahorro cero y turbo agresivo. Con batería permite bajar al 10 %. Un mínimo de cero permite que el procesador baje hasta donde admita el hardware. El límite en MHz es opcional.

## Ventilación

En Perfiles, arrastra cada punto horizontalmente para cambiar la temperatura y verticalmente para cambiar la velocidad solicitada. Se mantiene una separación de 3 °C y una curva ascendente. El último punto siempre pide el máximo. El eje Y representa el porcentaje del controlador, sin conversión a RPM. Los perfiles antiguos reciben temperaturas iniciales de 30, 45, 53, 58 y 62 °C. Guardar perfil conserva los puntos. Aplicar ajustes de CPU solo cambia el plan. Escanear compara las políticas leídas en Windows con los dos grupos de valores del editor. No mide la frecuencia de reloj.

La integración experimental del HP Pavilion Gaming 15-ec1xxx con placa 87B2 requiere el servicio de NoteBook FanControl instalado en la ruta habitual y el perfil HP Pavilion 17-ab240nd con la huella comprobada en este equipo. La aplicación gráfica de NBFC puede permanecer cerrada. La calibración de ese perfil es de otro modelo. La lectura puede diferir del objetivo y no acredita el giro real. Pulso bloquea el envío en otros equipos y si el servicio no está en automático o informa de estado crítico.

Probar 4 s solicita el máximo y después solicita volver al modo automático del servicio. No cierres el programa durante la prueba. Aplicar curva solicita elevación y confirmación. Alterna dos archivos propios en Configs del servicio y solicita activar uno de ellos. El controlador conserva sus registros y calibración anteriores. Se imponen los mínimos de la curva anterior y el máximo a 62 °C como muy tarde. La bajada usa histéresis. La curva dibujada es la solicitada. La curva enviada puede pedir más ventilación. Si todos los puntos valen 100 %, se pide el máximo desde el primero.

El servicio conserva la curva al cerrar Pulso. Escanear actualiza la lectura y el nombre del archivo activo. Restaurar reactiva el perfil original de NBFC, no el control de fábrica de la BIOS. El botón Volver al original de la cabecera se refiere únicamente a la CPU.
## Batería

Abre Pulso.exe y pulsa Batería. El aviso al 80 % viene activado. Cambia el umbral o desmarca el aviso y pulsa Guardar aviso. Deja Pulso abierto o minimizado. Recibe eventos de Windows sobre la carga (si falla el registro, consulta cada 15 segundos) y avisa una vez al alcanzar o superar el umbral con corriente. Se rearma al detectar desconexión o una carga inferior. Cerrar Pulso detiene los avisos. Desconecta manualmente el cargador para interrumpir la carga.

El panel conserva los resultados en memoria durante la sesión. Usa Actualizar informe para repetir la consulta. El panel usa un informe temporal de Windows para estimar el desgaste. En HP puede consultar opciones de BIOS con permisos de administrador. No modifica el firmware. En otras marcas solo están disponibles el informe y el aviso.

## Compilación

Desde PowerShell en este directorio ejecuta el comando que figura en Compilar.ps1. Pulso.exe --test genera battery-preview.png, battery-test.txt y test.txt en el directorio actual sin activar perfiles.




## Memoria y servicios

La pestaña Memoria lee la sesión actual al abrirla y al pulsar Actualizar. Agrupa por nombre y suma los conjuntos de trabajo, que pueden compartir páginas. El total de una fila no predice cuánto liberarás. Pulso no decide si una aplicación está en uso. Guarda el trabajo antes de confirmar el cierre normal de una ventana. Solo se admite una lista limitada de aplicaciones de terceros con nombre y empresa reconocidos. Si la aplicación permanece en la bandeja, utiliza Salir desde su propio menú.

Los botones de inicio y aplicaciones instaladas abren Configuración de Windows. Revisa solo aplicaciones personales que reconozcas. Si Windows ofrece permisos en segundo plano, restringirlos puede impedir sincronización y avisos.

Servicios permite detener o iniciar únicamente Bonjour de Apple en rutas conocidas. Mantén el servicio en ejecución si necesitas descubrir dispositivos en la red. Puede requerir permisos de administrador. No cambia el inicio automático. La prueba --test recorre las pestañas sin ejecutar cierres ni cambios de servicio y también genera memoria.png y servicios.png.



## Optimizar y restaurar

En Memoria, pulsa Optimizar y restaurar. Todas las opciones requieren selección y confirmación. No se cierran juegos en curso ni se modifican servicios de Windows.

- Segundo plano restringe los paquetes seleccionados mediante la directiva AppPrivacy para todo el equipo. Requiere administrador y una edición compatible. Puede afectar a avisos, invitaciones y sincronización. No controla todos los procesos de escritorio. Reinicia las aplicaciones o Windows. Restaurar lista retira la lista completa de Pulso antes de elegir una nueva.
- Pausar inicio mueve las entradas Run compatibles de la cuenta actual a HKCU\Software\Pulso\MemoryV1\Startup. Marca las pausadas y pulsa Restaurar selección para recuperarlas. El cambio afecta al próximo inicio de sesión.
- Solo obligatorios fija AllowTelemetry en 1 para todo el equipo. No desactiva el diagnóstico obligatorio. Restaurar diagnóstico elimina la directiva creada por Pulso.
- Pulso guarda marcadores de las directivas en HKLM\Software\Pulso\MemoryV1. Evita borrar estos datos antes de restaurar. Las directivas anteriores se protegen y los cambios externos incompatibles bloquean la restauración. Los ajustes persisten aunque retires el EXE. Restaura desde el mismo equipo y cuenta.

El ahorro depende de qué aplicaciones estaban activas. La prueba --test verifica los cambios en un espacio temporal aislado del registro de usuario.
