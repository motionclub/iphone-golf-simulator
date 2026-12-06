# Lobby vs game (hero sync)

LOBBY = the app's SceneKit hero (GolfArcade/Unity/CharacterAssets, MatchHeroSurfaces); GAME = Unity drawing the same hero, same pose, same cameras and lights.
Mean sRGB of the hero pixels; ratio = lobby/game luminance; MAD = mean absolute difference per channel over the hero pixels (0-255).

| shot | lobby mean | game mean | lum ratio | MAD |
|---|---|---|---|---|
| tennis male_default_body | (148,105,110) | (146,112,115) | 0.961 | 13.1 |
| tennis male_default_feet | (109,100,122) | (115,104,122) | 0.967 | 11.0 |
| tennis male_default_head | (189,91,77) | (169,100,89) | 0.978 | 17.4 |
| tennis male_default_torso | (146,99,107) | (143,107,113) | 0.954 | 13.1 |
| tennis male_s1_body | (148,105,110) | (146,112,115) | 0.961 | 13.1 |
| tennis male_s1_feet | (109,100,122) | (115,104,122) | 0.967 | 11.0 |
| tennis male_s1_head | (189,91,77) | (169,100,89) | 0.978 | 17.4 |
| tennis male_s1_torso | (146,99,107) | (143,107,113) | 0.954 | 13.1 |
| tennis male_s2_body | (148,106,95) | (142,110,103) | 0.983 | 13.6 |
| tennis male_s2_feet | (100,92,91) | (107,96,96) | 0.951 | 11.3 |
| tennis male_s2_head | (201,105,81) | (169,105,91) | 1.053 | 17.8 |
| tennis male_s2_torso | (149,99,99) | (139,103,105) | 0.990 | 12.7 |
| tennis male_s3_body | (157,147,157) | (159,145,150) | 1.008 | 15.0 |
| tennis male_s3_feet | (192,168,157) | (185,163,152) | 1.036 | 15.5 |
| tennis male_s3_head | (98,111,157) | (112,111,142) | 0.984 | 15.5 |
| tennis male_s3_torso | (152,145,159) | (155,143,151) | 1.011 | 15.7 |
| tennis male_s4_body | (128,115,88) | (136,121,102) | 0.947 | 14.0 |
| tennis male_s4_feet | (110,79,80) | (114,88,86) | 0.921 | 11.2 |
| tennis male_s4_head | (134,151,79) | (143,147,104) | 0.994 | 18.3 |
| tennis male_s4_torso | (120,120,91) | (128,122,104) | 0.967 | 12.7 |
| tennis male_s5_body | (183,152,120) | (173,147,129) | 1.035 | 21.1 |
| tennis male_s5_feet | (173,152,145) | (169,148,141) | 1.023 | 21.4 |
| tennis male_s5_head | (197,152,78) | (169,135,100) | 1.115 | 24.7 |
| tennis male_s5_torso | (197,166,130) | (180,154,135) | 1.074 | 20.5 |
| tennis female_default_body | (176,161,119) | (175,158,126) | 1.012 | 11.9 |
| tennis female_default_feet | (182,153,137) | (181,151,137) | 1.009 | 11.1 |
| tennis female_default_head | (161,165,78) | (154,152,93) | 1.066 | 15.0 |
| tennis female_default_torso | (176,163,117) | (174,159,125) | 1.019 | 12.1 |
| tennis female_s1_body | (176,161,119) | (175,158,126) | 1.012 | 11.9 |
| tennis female_s1_feet | (182,153,137) | (181,151,137) | 1.009 | 11.1 |
| tennis female_s1_head | (161,165,78) | (154,152,93) | 1.066 | 15.0 |
| tennis female_s1_torso | (176,163,117) | (174,159,125) | 1.019 | 12.1 |
| tennis female_s2_body | (163,112,97) | (158,113,101) | 1.002 | 10.7 |
| tennis female_s2_feet | (124,106,97) | (127,106,100) | 0.990 | 9.6 |
| tennis female_s2_head | (196,92,69) | (170,89,72) | 1.076 | 14.2 |
| tennis female_s2_torso | (167,108,102) | (158,109,103) | 1.013 | 9.8 |
| tennis female_s3_body | (146,136,150) | (149,135,146) | 0.999 | 10.5 |
| tennis female_s3_feet | (182,153,140) | (180,151,139) | 1.010 | 11.1 |
| tennis female_s3_head | (79,97,154) | (87,95,142) | 1.012 | 10.9 |
| tennis female_s3_torso | (141,134,152) | (144,133,148) | 1.002 | 10.4 |
| tennis female_s4_body | (138,126,92) | (142,129,101) | 0.971 | 11.0 |
| tennis female_s4_feet | (132,94,88) | (133,99,91) | 0.963 | 9.7 |
| tennis female_s4_head | (119,143,65) | (125,139,82) | 1.003 | 13.4 |
| tennis female_s4_torso | (133,132,95) | (137,132,103) | 0.990 | 9.8 |
| tennis female_s5_body | (179,145,109) | (175,143,116) | 1.013 | 15.6 |
| tennis female_s5_feet | (164,136,126) | (166,138,127) | 0.988 | 15.7 |
| tennis female_s5_head | (192,144,65) | (169,129,80) | 1.106 | 20.5 |
| tennis female_s5_torso | (191,155,115) | (181,148,120) | 1.041 | 14.6 |
| golf male_default_body | (60,88,100) | (77,92,101) | 0.928 | 10.6 |
| golf male_default_feet | (54,59,78) | (64,65,80) | 0.898 | 10.4 |
| golf male_default_head | (75,146,144) | (102,145,142) | 0.965 | 15.1 |
| golf male_default_torso | (57,91,103) | (75,94,103) | 0.931 | 10.4 |
| golf female_default_body | (134,99,96) | (133,101,96) | 0.991 | 9.0 |
| golf female_default_feet | (118,97,97) | (128,105,101) | 0.928 | 12.8 |
| golf female_default_head | (188,120,100) | (173,114,97) | 1.056 | 10.9 |
| golf female_default_torso | (128,92,91) | (126,93,90) | 1.001 | 8.3 |
