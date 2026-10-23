"""Deterministic selected relief shape, retained as editable sculpt parameters.

This is a controlled outline-distance sculpt, not procedural random surface noise.
The selected crest and curls rise into rounded ridges with a shallow carved channel
inside the original silhouette. No points are moved in X/Z; negative spaces persist.
"""
import math

def sculpt_profile(config):
    def profile(distance,side):
        amplitude=config['relief_height'] if side<0 else config['rear_relief_height']
        # Smoothly rise from the exact source outline into the leaf's broad dome.
        dome=amplitude*(1-math.exp(-distance/.038))
        rim=.005*math.exp(-((distance-config['relief_rim_width'])/.008)**2)
        channel=config['relief_channel_depth']*math.exp(-((distance-config['relief_channel_center'])/config['relief_channel_width'])**2)
        fade=min(1,distance/.006)
        return max(0,(dome+rim-channel)*fade)
    return profile
