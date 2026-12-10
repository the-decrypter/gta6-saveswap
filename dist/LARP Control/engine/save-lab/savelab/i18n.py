"""English (the default) and Spanish copy for Save Lab, and argparse message localisation."""

import re
from gettext import gettext

DEFAULT_LANGUAGE = 'en'
LANGUAGES = ('en', 'es')

MESSAGES = {
    'help_description': ('Examina y edita una copia local del modo historia de GTA VI.',
                         'Inspect and edit a local copy of a GTA VI story save.'),
    'help_language': ('idioma de la interfaz (inglés por defecto)', 'interface language (English by default)'),
    'help_help': ('muestra esta ayuda y sale', 'show this help message and exit'),
    'help_usage': ('uso: ', 'usage: '),
    'help_positionals': ('argumentos posicionales', 'positional arguments'),
    'help_options': ('opciones', 'options'),
    'help_engine': ('otra carpeta del motor Save Garage v{version}, para desarrollo (opcional: se usa el incluido)',
                    'another Save Garage v{version} engine folder, for development (optional: the bundled one is '
                    'used by default)'),
    'help_inspect': ('lee la copia y muestra sus valores y SHA-256', 'read the save and show its values and SHA-256'),
    'help_source': ('archivo JSAV descifrado', 'decrypted JSAV file'),
    'help_list_cheats': ('muestra nombres, identificadores y condiciones', 'show cheat names, IDs and requirements'),
    'help_edit': ('aplica cambios y crea un archivo JSAV nuevo', 'apply changes and create a new JSAV file'),
    'help_output': ('ruta para un archivo nuevo', 'path for a new file'),
    'help_config': ('archivo JSON de opciones', 'JSON options file'),
    'help_unlock_cheats': ('desbloquea los 62 trucos compatibles', 'unlock all 62 supported cheats'),
    'help_cheat': ('desbloquea un truco por nombre o identificador, repetible',
                   'unlock a cheat by name or ID, repeatable'),
    'help_full_armour': ('llena el blindaje y da al chaleco que cada personaje ya tiene su blindaje completo',
                         'refill armour and give the vest each character already owns its full armour'),
    'help_before_ending': ('activa la bandera anterior al final', 'enable post-story features before the ending'),
    'help_max_attributes': ('maximiza capacidades, niveles y habilidades; también devuelve al nivel máximo del juego '
                            'una fuerza que lo supera y repara el valor corporal (experimental)',
                            'max out capacities, levels and skills; also sets a strength above the game\'s top level '
                            'back to it and repairs the body value (experimental)'),
    'help_lucia_profile': ('puntuación del perfil criminal de Lucía', 'Lucía’s criminal profile score'),
    'help_jason_profile': ('puntuación del perfil criminal de Jason', 'Jason’s criminal profile score'),
    'help_health': ('salud actual de quien protagoniza el guardado', 'current health of the active character'),
    'local_file': ('Indica la ruta de un archivo local.', 'Provide the path to a local file.'),
    'file_size': ('El archivo supera el tamaño admitido.', 'The file exceeds the size limit.'),
    'jsav_required': ('Se requiere un archivo JSAV descifrado del modo historia.',
                      'A decrypted story-mode JSAV file is required.'),
    'invalid_sections': ('La tabla de secciones JSAV no es válida.', 'The JSAV section table is invalid.'),
    'section_overlaps': ('Una sección JSAV solapa otra o excede el archivo.',
                         'A JSAV section overlaps another section or extends beyond the file.'),
    'duplicate_section': ('El archivo repite una sección del modo historia.',
                          'The file contains a duplicate story-mode section.'),
    'unlock_lengths': ('Las listas de desbloqueos tienen longitudes distintas.',
                       'The unlock arrays have different lengths.'),
    'missing_sections': ('El archivo no contiene las secciones esperadas de GTA VI modo historia.',
                         'The file is missing the expected GTA VI story-mode sections.'),
    'unlock_structure': ('La estructura de desbloqueos no es compatible.', 'The unlock structure is unsupported.'),
    'unlock_range': ('Hay datos de desbloqueo fuera del rango esperado.', 'Some unlock data is outside the expected range.'),
    'engine_process': ('El motor no pudo procesar la copia ({error}).', 'The engine could not process the copy ({error}).'),
    'cheat_structure': ('La estructura de trucos de este guardado de historia no es compatible.',
                        'The cheat structure in this story save is unsupported.'),
    'duplicate_cheats': ('Los identificadores de trucos de este guardado están repetidos.',
                         'This save contains duplicate cheat IDs.'),
    'unknown_config': ('La configuración contiene opciones desconocidas.', 'The config file contains unknown options.'),
    'boolean_option': ('La opción {name} debe ser true o false.', 'The {name} option must be true or false.'),
    'range_option': ('La opción {name} debe ser un número de {low:g} a {high:g}.',
                     'The {name} option must be a number from {low:g} to {high:g}.'),
    'cheat_count': ('Indica entre 1 y 62 nombres o identificadores en cheat.', 'Provide 1 to 62 names or IDs in cheat.'),
    'cheat_conflict': ('Elige --unlock-cheats o una selección con --cheat.',
                       'Choose --unlock-cheats or select individual cheats with --cheat.'),
    'before_ending_requires_cheats': ('--allow-before-ending requiere seleccionar trucos.',
                                      '--allow-before-ending requires at least one selected cheat.'),
    'no_edits': ('Indica al menos un cambio para editar la copia.', 'Specify at least one change to edit the copy.'),
    'profile_mismatch': ('El perfil de {who} no coincide con el valor solicitado.',
                         'The profile for {who} does not match the requested value.'),
    'incomplete_meter': ('El medidor especial de {who} no está lleno.', 'The special meter for {who} is not full.'),
    'missing_vest': ('El chaleco de {who} no recibió su blindaje.', "{who}'s vest did not get its armour."),
    'skill_mismatch': ('Las habilidades de {who} no alcanzan el valor solicitado.',
                       'The skills for {who} do not reach the requested value.'),
    'attribute_verification': ('No se pudieron verificar los valores de {name}.', 'Could not verify the {name} values.'),
    'attribute_mismatch': ('El valor {key} de {who} no coincide con el valor solicitado.',
                           'The {key} value for {who} does not match the requested value.'),
    'health_mismatch': ('La salud no coincide con el valor solicitado.', 'Health does not match the requested value.'),
    'incomplete_armour': ('El blindaje no está lleno.', 'Armour is not full.'),
    'unknown_cheat': ('Truco desconocido: {pick}. Usa inspect --list-cheats.',
                      'Unknown cheat: {pick}. Use inspect --list-cheats.'),
    'character_changed_unlocks': ('Los cambios del personaje alteraron datos de desbloqueo.',
                                   'Character changes altered unlock data.'),
    'unexpected_unlocks': ('El motor produjo cambios inesperados en las listas de desbloqueos.',
                           'The engine made unexpected changes to the unlock arrays.'),
    'unlock_verification': ('No se pudo verificar un desbloqueo seleccionado.', 'Could not verify a selected unlock.'),
    'unselected_cheat_changed': ('Cambió un truco que no estaba seleccionado.', 'An unselected cheat changed.'),
    'output_exists': ('La ruta de salida ya existe. Indica un archivo nuevo.',
                      'The output path already exists. Choose a new file.'),
    'output_filesystem': ('La carpeta de salida requiere un disco local compatible con enlaces físicos.',
                          'The output directory needs a local drive that supports hard links.'),
    'plan_unknown_key': ('El plan contiene una clave desconocida: {key}.', 'The plan contains an unknown key: {key}.'),
    'plan_object': ('{key} debe ser un objeto JSON.', '{key} must be a JSON object.'),
    'plan_not_available': ('{key} todavía no está disponible en esta versión de Save Lab.',
                           '{key} is not available in this version of Save Lab yet.'),
    'money_list': ('money debe ser una lista de cambios {{"id", "value"}} o {{"id", "to": "max"}}.',
                   'money must be a list of {{"id", "value"}} or {{"id", "to": "max"}} changes.'),
    'money_entry': ('money[{index}] necesita un "id" y, o bien un "value" entero no negativo, o bien "to": "max".',
                    'money[{index}] needs an "id" and either a whole-number "value" that isn’t negative or '
                    '"to": "max".'),
    'duplicate_money': ('El saldo {id} aparece más de una vez en money.',
                        'The balance {id} appears more than once in money.'),
    'unknown_money': ('Este guardado no tiene el saldo {id}. Usa inspect para ver sus saldos.',
                      'This save has no balance {id}. Use inspect to list its balances.'),
    'money_above_max': ('El importe para {id} supera su máximo ({max}).',
                        'The amount for {id} is above its limit ({max}).'),
    'money_below_min': ('El importe para {id} está por debajo de su mínimo ({min}): ese dinero está en cajas de '
                        'capacidad desconocida y Save Garage lo conserva tal cual.',
                        'The amount for {id} is below its minimum ({min}): that money sits in boxes of unknown '
                        'capacity, which Save Garage keeps as they are.'),
    'money_verification': ('El saldo {id} no coincide con el valor solicitado.',
                           'The balance {id} does not match the requested value.'),
    'money_changed_unlocks': ('Los cambios de dinero alteraron datos de desbloqueo.',
                              'Money changes altered unlock data.'),
    'zero_not_stored': ('Los saldos de 0 no se guardan en la partida, así que no aparecen. Consigue algo de dinero '
                        'en el juego, guarda y vuelve a abrir la partida para editarlos.',
                        'Balances of 0 aren’t stored in the save, so they aren’t listed. Get a little money in the '
                        'game, save, and open the save again to edit them.'),
    'section_unavailable': ('No disponible para este guardado.', 'Not available for this save.'),
    'outfits_list': ('outfits debe ser un objeto {{"lucia"?: {{"add"?: [ids], "clear"?: [huecos]}}, "jason"?: {{...}}}}, '
                     'con cada id y cada hueco una sola vez.',
                     'outfits must be an object {{"lucia"?: {{"add"?: [ids], "clear"?: [slots]}}, "jason"?: {{...}}}}, '
                     'with each id and slot once.'),
    'unknown_outfit': ('Save Lab no ofrece el conjunto {id} para {who} en este guardado: solo ofrece los conjuntos '
                       'probados en una PS5, y solo cuando puede leer los conjuntos e inventario del personaje.',
                       'Save Lab doesn’t offer the outfit {id} for {who} in this save: it only offers the outfits '
                       'tested on a PS5, and only when it can read the character’s outfits and inventory.'),
    'outfit_slot_not_removable': ('El hueco de conjunto {slot} de {who} no se puede vaciar: solo se quita un conjunto '
                                  'guardado en un hueco que el juego muestra y que el personaje no lleva puesto.',
                                  '{who}’s outfit slot {slot} can’t be emptied: only a saved outfit in a slot the game '
                                  'lists, and that the character isn’t wearing, can be removed.'),
    'outfit_already_saved': ('{who} ya tiene el conjunto {name} en este guardado.',
                             '{who} already has the outfit {name} in this save.'),
    'outfit_no_room': ('Huecos libres de {who} para conjuntos guardados: {room}. El plan añade {count}. Quita alguno '
                       'o vacía antes un hueco.',
                       '{who}’s free saved-outfit slots: {room}. The plan adds {count}. Take some out, or empty a '
                       'slot first.'),
    'outfits_verification': ('Los conjuntos guardados de {who} no coinciden con lo previsto tras el cambio, así que no '
                             'se ha escrito nada.',
                             '{who}’s saved outfits don’t read back as planned, so nothing was written.'),
    'outfits_changed_unlocks': ('Los cambios de conjuntos también cambiarían los datos de desbloqueo del guardado, que '
                                'Save Lab deja como están, así que no se ha escrito nada. Añade los conjuntos de uno '
                                'en uno para ver cuál lo provoca.',
                                'The outfit changes would also change the save’s unlock data, which Save Lab leaves as '
                                'it is, so nothing was written. Add the outfits one at a time to find the one that '
                                'does it.'),
    'outfit_changes_unlocks': ('Añadir estos conjuntos a {who} también cambiaría los datos de desbloqueo del guardado, '
                               'que Save Lab deja como están, así que no se ha escrito nada. Desmárcalos y vuelve a '
                               'intentarlo: {names}.',
                               'Adding these outfits for {who} would also change the save’s unlock data, which Save '
                               'Lab leaves as it is, so nothing was written. Untick them and try again: {names}.'),
    'completion_parts': ('completion.parts debe ser "tested" o una lista de nombres de partes.',
                         'completion.parts must be "tested" or a list of part names.'),
    'unknown_completion_part': ('Parte de completado desconocida: {part}.', 'Unknown completion part: {part}.'),
    'completion_part_unavailable': ('La parte {part} no está disponible para este guardado.',
                                    'The {part} part is not available for this save.'),
    'completion_verification': ('No se pudo verificar el cambio de completado.',
                                'The completion change could not be verified.'),
    'completion_changed_unlocks': ('Los cambios de completado alteraron datos de desbloqueo.',
                                   'Completion changes altered unlock data.'),
    'advanced_required': ('Editar estadísticas es experimental: activa "advanced": true para hacerlo.',
                          'Editing stats is experimental: turn on "advanced": true to do it.'),
    'stats_list': ('stats debe ser una lista de cambios {{"key", "value"}}.',
                   'stats must be a list of {{"key", "value"}} changes.'),
    'stat_entry': ('stats[{index}] necesita una "key" y un "value".', 'stats[{index}] needs a "key" and a "value".'),
    'unknown_stat': ('Este guardado no tiene la estadística {key}. Usa la lista de estadísticas para ver sus claves.',
                     'This save has no stat {key}. Use the stats list to see its keys.'),
    'stat_type': ('El valor de {key} debe ser del tipo de la estadística ({type}).',
                  'The value for {key} must be of the stat’s type ({type}).'),
    'stat_range': ('El valor de {key} debe ser un número finito de {low} a {high}.',
                   'The value for {key} must be a finite number from {low} to {high}.'),
    'duplicate_stat': ('La estadística {key} aparece más de una vez en stats.',
                       'The stat {key} appears more than once in stats.'),
    'stat_protected': ('La estadística {key} es un saldo: cámbiala en la pestaña Dinero.',
                       'The stat {key} is a balance: change it in the Money tab.'),
    'stats_verification': ('La estadística {key} no coincide con el valor esperado tras el cambio.',
                           'The stat {key} does not match the expected value after the change.'),
    'stats_changed_unlocks': ('Los cambios de estadísticas alteraron datos de desbloqueo.',
                              'Stat changes altered unlock data.'),
    'stats_page': ('La búsqueda de estadísticas necesita un texto, un inicio de 0 o más y un límite de 1 a {limit}.',
                   'A stats search needs text, an offset of 0 or more and a limit from 1 to {limit}.'),
    # The JSON-RPC service (savelab.service): its own errors, and plan wording for messages that name CLI options.
    'no_save_open': ('Abre primero una partida.', 'Open a save first.'),
    'input_unreadable': ('No se pudo leer el archivo. Comprueba que existe y que tienes permiso para abrirlo.',
                         'Couldn’t read the file. Check that it exists and that you can open it.'),
    'output_folder': ('No se puede crear el archivo en esa carpeta: comprueba que existe y que puedes escribir en '
                      'ella.', 'Can’t create the file in that folder: check that it exists and that you can write '
                      'to it.'),
    'internal_error': ('Error interno del servicio: {error}', 'Internal service error: {error}'),
    'invalid_json': ('Cada línea debe ser una petición JSON-RPC.', 'Each line must be one JSON-RPC request.'),
    'invalid_request': ('La petición JSON-RPC no es válida.', 'The JSON-RPC request is invalid.'),
    'unknown_method': ('Método desconocido: {method}.', 'Unknown method: {method}.'),
    'bad_params': ('Parámetros no válidos para {method}: {detail}.', 'Invalid parameters for {method}: {detail}.'),
    'plan_before_ending_requires_cheats': ('Usar trucos antes del final requiere seleccionar al menos un truco.',
                                           'Using cheats before the ending requires at least one selected cheat.'),
    'plan_cheat_count': ('Elige entre 1 y 62 trucos por nombre o identificador.',
                         'Choose 1 to 62 cheats by name or ID.'),
    'plan_unknown_cheat': ('Truco desconocido: {pick}. Consulta la lista de trucos.',
                           'Unknown cheat: {pick}. Check the cheat list.'),
    'plan_unknown_money': ('Este guardado no tiene el saldo {id}. Vuelve a leer la partida para ver sus saldos.',
                           'This save has no balance {id}. Read the save again to list its balances.'),
    'change_bank': ('Cuenta bancaria', 'Bank account'),
    'change_outfit_slot': ('Hueco de conjunto {number} ({owner})', 'Saved outfit slot {number} ({owner})'),
    'change_outfit_empty': ('Vacío', 'Empty'),
    # A leftover: a name the game left in a slot with no garments.
    'change_outfit_leftover': ('Vaciado por el juego', 'Emptied by the game'),
    'change_outfit_saved': ('Conjunto guardado', 'Saved outfit'),
    # The name the game gives an outfit a player saves ("Outfit" in the English game).
    'change_outfit_default': ('Conjunto', 'Outfit'),
    'change_savings': ('Ahorros familiares', 'Family Savings'),
    'change_cash': ('Efectivo ({owner})', 'Cash ({owner})'),
    'change_completion': ('100 % de completado', '100% completion'),
    'change_cheats': ('Trucos desbloqueados', 'Cheats unlocked'),
    'change_before_ending': ('Trucos antes del final', 'Cheats before the ending'),
    'missing_engine_module': ('Falta {module}.py en el motor Save Garage v{version}. Reinstala Save Lab o revisa la '
                              'carpeta del motor que elegiste.',
                              '{module}.py is missing from the Save Garage v{version} engine. Reinstall Save Lab, or '
                              'check the engine folder you chose.'),
    'engine_hash_mismatch': ('La huella de {module}.py no coincide con Save Garage v{version}. Reinstala Save Lab o '
                             'revisa la carpeta del motor que elegiste.',
                             'The hash of {module}.py does not match Save Garage v{version}. Reinstall Save Lab, or '
                             'check the engine folder you chose.'),
    'engine_module_loaded': ('El módulo {module} ya está cargado. Ejecuta el comando en un proceso nuevo.',
                             'The {module} module is already loaded. Run this command in a new process.'),
    # Engine v1.54.0: a cheat table the engine can't read, the autosave size limit, and the engine's own refusals
    # (errors.ENGINE_REFUSALS). Each refusal also carries the engine's detail, which is not shown in the text.
    'cheats_unavailable': ('Los trucos no están disponibles para este guardado: el motor no reconoce su tabla de '
                           'trucos. El resto de cambios sí funcionan.',
                           'Cheats aren’t available for this save: the engine doesn’t recognise its cheat table. '
                           'Every other edit still works.'),
    'autosave_too_big': ('El resultado ocupa {size} bytes y el juego no puede leer un autoguardado de más de {max}. '
                         'Haz los cambios sobre un guardado manual en lugar del autoguardado.',
                         'The result is {size} bytes, and the game can’t read an autosave larger than {max}. Make '
                         'the changes on a manual save slot instead of the autosave.'),
    'engine_weapons_lost': ('El motor canceló el cambio porque un personaje habría perdido un arma. No se ha '
                            'escrito nada.',
                            'The engine stopped the change because a character would have lost a weapon. Nothing '
                            'was written.'),
    'engine_item_limit': ('El inventario de este guardado está lleno: el cambio necesita más objetos de los que el '
                          'juego admite.',
                          'This save’s inventory is full: the change needs more items than the game allows.'),
    'engine_out_of_range': ('El motor rechazó un valor por estar fuera del rango que admite el juego.',
                            'The engine refused a value that is outside the range the game allows.'),
    'engine_outfits_layout': ('El motor no reconoce la estructura de los conjuntos guardados de este guardado.',
                              'The engine doesn’t recognise the layout of this save’s saved outfits.'),
    'engine_items_layout': ('El motor no reconoce la estructura del inventario de este guardado.',
                            'The engine doesn’t recognise the layout of this save’s inventory.'),
    'engine_inventory_damaged': ('El inventario de este guardado parece dañado, así que el motor no lo modifica.',
                                 'This save’s inventory looks damaged, so the engine won’t change it.'),
    'engine_guid_overflow': ('El motor no puede crear más identificadores de objeto en este guardado.',
                             'The engine can’t create any more item IDs in this save.'),
    'engine_not_offered': ('El motor no ofrece ese cambio para este guardado.',
                           'The engine doesn’t offer that change for this save.'),
    'engine_ledger_not_found': ('El motor no encontró el registro de pagos pendientes de este guardado.',
                                'The engine couldn’t find this save’s pending-payments ledger.'),
    'engine_bad_request': ('El motor rechazó la petición de cambio por no ser válida.',
                           'The engine refused the change request as invalid.'),
    'engine_verify_failed': ('El motor no pudo verificar su propio cambio, así que no se ha escrito nada.',
                             'The engine couldn’t verify its own change, so nothing was written.'),
    'engine_outfit_slot_twice': ('El cambio usaría el mismo hueco de conjunto dos veces.',
                                 'The change would use the same outfit slot twice.'),
}


def translate(language, message_id, **values):
    spanish, english = MESSAGES[message_id]
    return (english if language == 'en' else spanish).format(**values)


ARGPARSE_ERRORS = {
    'the following arguments are required: %s': 'Los siguientes argumentos son obligatorios: {value}',
    'unrecognized arguments: %s': 'Argumentos no reconocidos: {value}',
    'ambiguous option: %(option)s could match %(matches)s': 'Opción ambigua: {option} podría coincidir con {matches}',
    'invalid choice: %(value)r (choose from %(choices)s)': 'Opción no válida: {value} (elige entre {choices})',
    'invalid %(type)s value: %(value)r': 'Valor de tipo {type} no válido: {value}',
    'ignored explicit argument %r': 'Argumento explícito ignorado: {value}',
    'expected one argument': 'Se esperaba un argumento',
}
ARGPARSE_ARGUMENT = 'argument %(argument_name)s: %(message)s'
ARGPARSE_FIELD = re.compile(r'%(?:\((\w+)\))?[rs]')


def _argument_fields(template, message):
    # argparse's standard diagnostics may already be translated by the OS.
    parts = ARGPARSE_FIELD.split(gettext(template))
    pattern = re.escape(parts[0])
    for name, literal in zip(parts[1::2], parts[2::2]):
        pattern += f'(?P<{name or "value"}>.*?)' + re.escape(literal)
    match = re.fullmatch(pattern, message, re.DOTALL)
    return match.groupdict() if match else None


def localize_argument_error(language, message):
    argument = _argument_fields(ARGPARSE_ARGUMENT, message)
    detail = argument['message'] if argument else message
    for english, spanish in ARGPARSE_ERRORS.items():
        fields = _argument_fields(english, detail)
        if fields is not None:
            template = spanish if language == 'es' else ARGPARSE_FIELD.sub(
                lambda field: '{' + (field[1] or 'value') + '}', english,
            )
            detail = template.format(**fields)
            break
    if argument:
        prefix = 'argumento' if language == 'es' else 'argument'
        return f"{prefix} {argument['argument_name']}: {detail}"
    return detail
