' MACHINE CODE IN DATA, POKED INTO HIGH MEMORY
' CLEAR 59999 keeps BASIC below 60000. The compiler does the same: code, variables and strings all stay at or below 59999.
'
'   60000  21 00 59     LD HL,22784     ; colour the middle third of the screen
'          11 01 59     LD DE,22785
'          01 FF 00     LD BC,255
'          36 28        LD (HL),40
'          ED B0        LDIR
'          01 60 EA     LD BC,60000
'          C9           RET
10 CLEAR 59999: RESTORE 9000
20 FOR a=60000 TO 60016: READ b: POKE a,b: NEXT a
30 LET a=USR 60000
40 PRINT "Called ";a
9000 DATA 33,0,89,17,1,89,1,255,0,54,40,237,176,1,96,234,201
