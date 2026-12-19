# Candidate C of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.3): a MIDI Remote Script
# of our own, as a prototype. Also the agent's hands in Live (§5.2, S4). Not a product.
from __future__ import absolute_import


def create_instance(c_instance):
    from .surface import LinkSpike
    return LinkSpike(c_instance)
