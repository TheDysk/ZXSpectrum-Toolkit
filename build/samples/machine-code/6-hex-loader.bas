' MACHINE CODE AS HEX TEXT IN DATA
' The same idea as the last sample, with pairs of hex digits in a string.
'
'   60000  01 D2 04     LD BC,1234
'          C9           RET
10 CLEAR 59999: RESTORE 9000
20 READ d$: FOR n=0 TO LEN d$-1 STEP 2
30 LET h=CODE d$(n+1)-48-7*(d$(n+1)>"9"): LET l=CODE d$(n+2)-48-7*(d$(n+2)>"9")
40 POKE 60000+n/2,16*h+l: NEXT n
50 PRINT "The code returned ";USR 60000
9000 DATA "01D204C9"
