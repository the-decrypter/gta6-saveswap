"""The one exception type Save Lab raises for recoverable local failures, and the engine call that raises it."""

from savelab.i18n import DEFAULT_LANGUAGE, translate


class LabError(Exception):
    """A recoverable local failure translated at the CLI boundary."""

    def __init__(self, message_id, **values):
        self.message_id = message_id
        self.values = values
        super().__init__(self.localized(DEFAULT_LANGUAGE))

    def localized(self, language):
        return translate(language, self.message_id, **self.values)


# Refusals the Save Garage v1.54.0 engine raises as a SaveError whose str() is the code (money.SaveError, savedit.SaveError
# and featurelib.FeatureError), and the message Save Lab shows for each. Any other failure is engine_process.
ENGINE_REFUSALS = {
    'weapons_lost': 'engine_weapons_lost',
    'item_limit': 'engine_item_limit',
    'out_of_range': 'engine_out_of_range',
    'outfits_layout': 'engine_outfits_layout',
    'items_layout': 'engine_items_layout',
    'inventory_damaged': 'engine_inventory_damaged',
    'guid_overflow': 'engine_guid_overflow',
    'not_offered': 'engine_not_offered',
    'cheats_layout': 'cheats_unavailable',
    'ledger_not_found': 'engine_ledger_not_found',
    'bad_request': 'engine_bad_request',
    'verify_failed': 'engine_verify_failed',
    'outfit_slot_twice': 'engine_outfit_slot_twice',
    'weight_withdrawn': 'engine_bad_request',
}
ENGINE_ERROR_CLASS = 'SaveError'


def engine_refusal(error):
    """The message id for an engine refusal: a SaveError (or a subclass, like FeatureError) whose code is known."""
    if not any(cls.__name__ == ENGINE_ERROR_CLASS for cls in type(error).__mro__):
        return None
    return ENGINE_REFUSALS.get(str(error))


def call_engine(function, *args):
    """Call a Save Garage engine function. A known engine refusal becomes its own message (ENGINE_REFUSALS), with the
    engine's detail when it gives one; any other failure inside the engine becomes LabError('engine_process')."""
    try:
        return function(*args)
    except Exception as error:
        message_id = engine_refusal(error)
        if message_id is not None:
            raise LabError(message_id, detail=getattr(error, 'detail', None)) from error
        raise LabError('engine_process', error=error) from error


DETAIL_LIMIT = 200


def type_and_message(error):
    return f'{type(error).__name__}: {error}'


def short_cause(error):
    """One line, at most DETAIL_LIMIT characters, saying why a section couldn't be read: a LabError's message id
    (followed by the engine's own exception for engine_process), otherwise the exception's type and message."""
    if not isinstance(error, LabError):
        text = type_and_message(error)
    elif error.message_id == 'engine_process' and error.__cause__ is not None:
        text = f'{error.message_id}: {type_and_message(error.__cause__)}'
    else:
        text = error.message_id
    return ' '.join(text.split())[:DETAIL_LIMIT]
